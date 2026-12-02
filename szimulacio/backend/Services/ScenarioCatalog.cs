using System.Text.Json;
using System.Text.Json.Serialization;
using backend.Models;

namespace backend.Services;

public class ScenarioCatalog
{
    private readonly Dictionary<string, Scenario> _scenarios;

    public ScenarioCatalog(IWebHostEnvironment environment)
    {
        var directory = Path.Combine(environment.ContentRootPath, "Scenarios");

        if (!Directory.Exists(directory))
        {
            throw new DirectoryNotFoundException(
                $"Scenario directory was not found: {directory}");
        }

        var options = new JsonSerializerOptions
        {
            PropertyNameCaseInsensitive = true
        };
        options.Converters.Add(new JsonStringEnumConverter());

        _scenarios = new Dictionary<string, Scenario>(
            StringComparer.OrdinalIgnoreCase);

        foreach (var file in Directory.GetFiles(directory, "*.json"))
        {
            var json = File.ReadAllText(file);
            var scenario = JsonSerializer.Deserialize<Scenario>(json, options);

            if (scenario is null)
            {
                throw new InvalidOperationException(
                    $"Could not read scenario file: {file}");
            }

            if (string.IsNullOrWhiteSpace(scenario.Id))
            {
                throw new InvalidOperationException(
                    $"Scenario in {file} has no id.");
            }

            ValidateSteps(scenario);

            if (!_scenarios.TryAdd(scenario.Id, scenario))
            {
                throw new InvalidOperationException(
                    $"Duplicate scenario id: {scenario.Id}");
            }
        }
    }

    private static void ValidateSteps(Scenario scenario)
    {
        for (var index = 0; index < scenario.Steps.Count; index++)
        {
            var step = scenario.Steps[index];

            if (step.RepeatOfStep is not { } repeatedIndex)
            {
                continue;
            }

            if (step.RawBody is not null)
            {
                throw new InvalidOperationException(
                    $"Scenario {scenario.Id}, step {index}: rawBody and repeatOfStep cannot be used together.");
            }

            if (repeatedIndex < 0 || repeatedIndex >= index)
            {
                throw new InvalidOperationException(
                    $"Scenario {scenario.Id}, step {index}: repeatOfStep must point to an earlier step.");
            }

            if (scenario.Steps[repeatedIndex].RawBody is not null)
            {
                throw new InvalidOperationException(
                    $"Scenario {scenario.Id}, step {index}: repeatOfStep cannot point to a rawBody step.");
            }
        }
    }

    public IReadOnlyCollection<Scenario> GetAll()
    {
        return _scenarios.Values.ToArray();
    }

    public bool TryGet(string id, out Scenario? scenario)
    {
        return _scenarios.TryGetValue(id, out scenario);
    }
}