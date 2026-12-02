using incidenskezelo_backend.Auth;
using incidenskezelo_backend.Controllers;
using incidenskezelo_backend.Data;
using incidenskezelo_backend.Models;
using incidenskezelo_backend.Services;
using incidenskezelo_backend.Services.IncidentAutomation;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace incidenskezelo_backend.Tests.Controllers;

[TestClass]
public class AuthorizationTests
{
    private WebApplication _app = null!;
    private HttpClient _client = null!;

    [TestInitialize]
    public async Task Setup()
    {
        var builder = WebApplication.CreateBuilder();

        builder.WebHost.UseTestServer();

        builder.Services
            .AddControllers()
            .AddApplicationPart(typeof(IncidentsController).Assembly)
            .AddJsonOptions(options =>
                options.JsonSerializerOptions.Converters.Add(
                    new JsonStringEnumConverter(allowIntegerValues: false)));

        var databaseName = Guid.NewGuid().ToString();
        builder.Services.AddDbContext<AppDbContext>(options =>
            options.UseInMemoryDatabase(databaseName));

        builder.Services.AddSingleton(TimeProvider.System);
        builder.Services.AddScoped<IIncidentService, IncidentService>();
        builder.Services.AddScoped<EventService>();
        builder.Services.AddScoped<IncidentCorrelationService>();
        builder.Services.AddScoped<AutomaticIncidentService>();

        builder.Services
            .AddAuthentication(HeaderAuthHandler.SchemeName)
            .AddScheme<AuthenticationSchemeOptions, HeaderAuthHandler>(
                HeaderAuthHandler.SchemeName,
                _ => { });

        builder.Services.AddAuthorizationBuilder().AddAppPolicies();

        _app = builder.Build();

        _app.UseAuthentication();
        _app.UseAuthorization();
        _app.MapControllers();

        await _app.StartAsync();
        _client = _app.GetTestClient();
    }

    [TestCleanup]
    public async Task Cleanup()
    {
        _client.Dispose();
        await _app.DisposeAsync();
    }

    [TestMethod]
    public async Task GetIncidents_NoUser_ReturnsUnauthorized()
    {
        using var response = await SendAsync(HttpMethod.Get, "/api/incidents", user: null);

        Assert.AreEqual(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [TestMethod]
    public async Task CreateIncident_PendingUser_ReturnsForbiddenAndDoesNotCreateIncident()
    {
        using var response = await SendAsync(
            HttpMethod.Post,
            "/api/incidents",
            "1:Pending",
            """{"title":"Pending user incident","description":"Should not be saved","priority":"High"}""");

        Assert.AreEqual(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.AreEqual(0, await CountIncidentsAsync());
    }

    [TestMethod]
    public async Task GetUsers_Operator_ReturnsForbidden()
    {
        using var response = await SendAsync(HttpMethod.Get, "/api/users", "1:Operator");

        Assert.AreEqual(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [TestMethod]
    public async Task ChangeUserRole_Operator_ReturnsForbidden()
    {
        using var response = await SendAsync(
            HttpMethod.Put,
            "/api/users/2/role",
            "1:Operator",
            """{"role":"Admin"}""");

        Assert.AreEqual(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [TestMethod]
    public async Task UpdateComment_OtherUsersComment_ReturnsForbiddenAndKeepsBody()
    {
        var incidentId = await CreateIncidentAsync("1:Operator");
        using var created = await SendAsync(
            HttpMethod.Post,
            $"/api/incidents/{incidentId}/comments",
            "1:Operator",
            """{"body":"Original comment"}""");
        Assert.AreEqual(HttpStatusCode.Created, created.StatusCode, await created.Content.ReadAsStringAsync());
        var comment = await ReadJsonAsync(created);
        var commentIndex = comment.GetProperty("commentIndex").GetInt32();
        var revision = comment.GetProperty("bodyRevision").GetInt32();

        using var response = await SendAsync(
            HttpMethod.Patch,
            $"/api/incidents/{incidentId}/comments/{commentIndex}",
            "2:Operator",
            $$"""{"body":"Changed by someone else","expectedRevision":{{revision}}}""");

        Assert.AreEqual(HttpStatusCode.Forbidden, response.StatusCode);

        using var current = await SendAsync(
            HttpMethod.Get,
            $"/api/incidents/{incidentId}/comments/{commentIndex}",
            "1:Operator");
        Assert.AreEqual(
            "Original comment",
            (await ReadJsonAsync(current)).GetProperty("body").GetString());
    }

    private async Task<string> CreateIncidentAsync(string user)
    {
        using var response = await SendAsync(
            HttpMethod.Post,
            "/api/incidents",
            user,
            """{"title":"Authorization test","description":"Incident for comment tests","priority":"High"}""");

        Assert.AreEqual(HttpStatusCode.Created, response.StatusCode);

        return (await ReadJsonAsync(response)).GetProperty("id").GetString()!;
    }

    private async Task<HttpResponseMessage> SendAsync(
        HttpMethod method,
        string url,
        string? user,
        string? json = null)
    {
        using var request = new HttpRequestMessage(method, url);

        if (user is not null)
        {
            request.Headers.Add(HeaderAuthHandler.HeaderName, user);
        }

        if (json is not null)
        {
            request.Content = new StringContent(json, Encoding.UTF8, "application/json");
        }

        return await _client.SendAsync(request);
    }

    private static async Task<JsonElement> ReadJsonAsync(HttpResponseMessage response)
    {
        return await response.Content.ReadFromJsonAsync<JsonElement>();
    }

    private async Task<int> CountIncidentsAsync()
    {
        using var scope = _app.Services.CreateScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        return await dbContext.Incidents.CountAsync();
    }

    private sealed class HeaderAuthHandler(
        IOptionsMonitor<AuthenticationSchemeOptions> options,
        ILoggerFactory logger,
        UrlEncoder encoder)
        : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
    {
        public const string SchemeName = "TestHeader";

        public const string HeaderName = "X-Test-User";

        protected override Task<AuthenticateResult> HandleAuthenticateAsync()
        {
            if (!Request.Headers.TryGetValue(HeaderName, out var value))
            {
                return Task.FromResult(AuthenticateResult.NoResult());
            }

            var parts = value.ToString().Split(':');
            var claims = new[]
            {
                new Claim(TokenClaims.UserId, parts[0]),
                new Claim(TokenClaims.Name, $"Test user {parts[0]}"),
                new Claim(TokenClaims.Role, parts[1])
            };

            var identity = new ClaimsIdentity(
                claims,
                SchemeName,
                TokenClaims.Name,
                TokenClaims.Role);
            var ticket = new AuthenticationTicket(new ClaimsPrincipal(identity), SchemeName);

            return Task.FromResult(AuthenticateResult.Success(ticket));
        }
    }
}
