using backend.Services;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.FileProviders;

namespace szimulacio.Tests.Services;

[TestClass]
public class ScenarioCatalogTests
{
    [TestMethod]
    public void Constructor_ScenarioFiles_LoadsAllScenarios()
    {
        var catalog = new ScenarioCatalog(new TestWebHostEnvironment(AppContext.BaseDirectory));

        var ids = catalog.GetAll().Select(scenario => scenario.Id).ToArray();

        CollectionAssert.IsSubsetOf(
            new[]
            {
                "service-outage",
                "shared-database-failure",
                "gradual-performance-degradation",
                "transient-failure-recovery",
                "event-processing-error",
                "duplicate-and-out-of-order-events",
                "payment-outage",
                "unlinked-events"
            },
            ids);
    }

    [TestMethod]
    public void Constructor_RepeatOfLaterStep_ThrowsInvalidOperation()
    {
        var contentRoot = Directory.CreateTempSubdirectory();
        var scenariosFolder = Directory.CreateDirectory(Path.Combine(contentRoot.FullName, "Scenarios"));
        File.WriteAllText(
            Path.Combine(scenariosFolder.FullName, "bad.json"),
            """{ "id": "bad", "steps": [ { "repeatOfStep": 1 }, { "serviceCode": "web-portal" } ] }""");

        try
        {
            Assert.ThrowsExactly<InvalidOperationException>(
                () => new ScenarioCatalog(new TestWebHostEnvironment(contentRoot.FullName)));
        }
        finally
        {
            contentRoot.Delete(recursive: true);
        }
    }

    [TestMethod]
    public void Constructor_RepeatOfRawBodyStep_ThrowsInvalidOperation()
    {
        var contentRoot = Directory.CreateTempSubdirectory();
        var scenariosFolder = Directory.CreateDirectory(Path.Combine(contentRoot.FullName, "Scenarios"));
        File.WriteAllText(
            Path.Combine(scenariosFolder.FullName, "bad.json"),
            """{ "id": "bad", "steps": [ { "rawBody": { "eventType": "DiskFull" } }, { "repeatOfStep": 0 } ] }""");

        try
        {
            Assert.ThrowsExactly<InvalidOperationException>(
                () => new ScenarioCatalog(new TestWebHostEnvironment(contentRoot.FullName)));
        }
        finally
        {
            contentRoot.Delete(recursive: true);
        }
    }

    private sealed class TestWebHostEnvironment : IWebHostEnvironment
    {
        public TestWebHostEnvironment(string contentRootPath)
        {
            ContentRootPath = contentRootPath;
        }

        public string ContentRootPath { get; set; }

        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();

        public string ApplicationName { get; set; } = "szimulacio.Tests";

        public string EnvironmentName { get; set; } = "Test";

        public string WebRootPath { get; set; } = string.Empty;

        public IFileProvider WebRootFileProvider { get; set; } = new NullFileProvider();
    }
}
