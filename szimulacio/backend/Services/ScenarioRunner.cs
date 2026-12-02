using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using backend.Models;

namespace backend.Services;

public class ScenarioRunner
{
    private readonly IEventPublisher _publisher;
    private readonly ILogger<ScenarioRunner> _logger;
    private readonly object _lock = new();

    private bool _isRunning;

    public ScenarioRunner(
        IEventPublisher publisher,
        ILogger<ScenarioRunner> logger)
    {
        _publisher = publisher;
        _logger = logger;
    }

    public bool TryStart(Scenario scenario)
    {
        lock (_lock)
        {
            if (_isRunning)
            {
                return false;
            }

            _isRunning = true;
        }

        _ = Task.Run(() => RunAsync(scenario));

        return true;
    }

    private static SimulationEvent CreateEvent(
        Scenario scenario,
        ScenarioStep step,
        DateTime startedAtUtc)
    {
        return new SimulationEvent
        {
            CorrelationKey = step.CorrelationKey,
            ServiceCode = step.ServiceCode,
            EventType = step.EventType,
            Severity = step.Severity,
            OccurredAtUtc = GetOccurredAtUtc(step, startedAtUtc),
            Summary = step.Summary,
            Payload = AddScenarioDescription(step.Payload, scenario.Description)
        };
    }

    private static object? AddScenarioDescription(object? payload, string description)
    {
        if (string.IsNullOrWhiteSpace(description))
        {
            return payload;
        }

        var payloadNode = payload is null
            ? new JsonObject()
            : JsonSerializer.SerializeToNode(payload);

        if (payloadNode is not JsonObject payloadObject)
        {
            return payload;
        }

        payloadObject["scenarioDescription"] = description;

        return payloadObject;
    }

    private static DateTime GetOccurredAtUtc(ScenarioStep step, DateTime startedAtUtc)
    {
        if (step.OccurredAtOffsetSeconds is { } offsetSeconds)
        {
            return startedAtUtc.AddSeconds(offsetSeconds);
        }

        return DateTime.UtcNow;
    }

    private static byte[] ToRawBytes(JsonElement rawBody)
    {
        var text = rawBody.ValueKind == JsonValueKind.String
            ? rawBody.GetString() ?? string.Empty
            : rawBody.GetRawText();

        return Encoding.UTF8.GetBytes(text);
    }

    private async Task RunAsync(Scenario scenario)
    {
        _logger.LogInformation(
            "Scenario {ScenarioId} started.",
            scenario.Id);

        try
        {
            var startedAtUtc = DateTime.UtcNow;
            var sentEvents = new Dictionary<int, SimulationEvent>();

            for (var index = 0; index < scenario.Steps.Count; index++)
            {
                var step = scenario.Steps[index];

                await Task.Delay(TimeSpan.FromSeconds(step.DelaySeconds));

                EventPublishResult result;

                if (step.RawBody is { } rawBody)
                {
                    result = await _publisher.PublishRawAsync(
                        ToRawBytes(rawBody),
                        CancellationToken.None);
                }
                else
                {
                    var simulatedEvent = step.RepeatOfStep is { } repeatedIndex
                        ? sentEvents[repeatedIndex]
                        : CreateEvent(scenario, step, startedAtUtc);

                    sentEvents[index] = simulatedEvent;

                    result = await _publisher.PublishAsync(
                        simulatedEvent,
                        CancellationToken.None);
                }

                if (result.IsPublished)
                {
                    _logger.LogInformation(
                        "Event from scenario {ScenarioId} published.",
                        scenario.Id);
                }
                else
                {
                    _logger.LogWarning(
                        "Could not publish event from scenario {ScenarioId}: {Error}",
                        scenario.Id,
                        result.Error);
                }
            }
        }
        catch (Exception exception)
        {
            _logger.LogError(
                exception,
                "Scenario {ScenarioId} failed.",
                scenario.Id);
        }
        finally
        {
            lock (_lock)
            {
                _isRunning = false;
            }

            _logger.LogInformation(
                "Scenario {ScenarioId} finished.",
                scenario.Id);
        }
    }
}