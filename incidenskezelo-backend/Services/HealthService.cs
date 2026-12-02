using incidenskezelo_backend.Configuration;
using incidenskezelo_backend.Contracts;
using incidenskezelo_backend.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace incidenskezelo_backend.Services;

public sealed class HealthService(
    AppDbContext dbContext,
    BrokerConnectionState brokerState,
    HttpClient httpClient,
    IOptions<SimulatorOptions> simulatorOptions)
{
    private const string Ok = "ok";
    private const string Unavailable = "unavailable";

    public async Task<HealthResponse> GetAsync(CancellationToken cancellationToken)
    {
        var databaseConnected = await dbContext.Database.CanConnectAsync(cancellationToken);
        var lastEventReceivedAtUtc = databaseConnected
            ? await dbContext.Events.MaxAsync(e => (DateTime?)e.ReceivedAtUtc, cancellationToken)
            : null;
        var simulatorReachable = await IsSimulatorReachableAsync(cancellationToken);

        return new HealthResponse(
            Ok,
            databaseConnected ? Ok : Unavailable,
            brokerState.IsConnected ? Ok : Unavailable,
            simulatorReachable ? Ok : Unavailable,
            lastEventReceivedAtUtc);
    }

    private async Task<bool> IsSimulatorReachableAsync(CancellationToken cancellationToken)
    {
        try
        {
            var url = new Uri(new Uri(simulatorOptions.Value.BaseUrl), "api/simulator/scenarios");
            using var response = await httpClient.GetAsync(url, cancellationToken);
            return response.IsSuccessStatusCode;
        }
        catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException or UriFormatException)
        {
            return false;
        }
    }
}
