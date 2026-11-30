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

    private async Task RunAsync(Scenario scenario)
    {
        _logger.LogInformation(
            "Scenario {ScenarioId} started.",
            scenario.Id);

        // Egy időalap az egész forgatókönyvhöz, nem külön-külön minden lépéshez.
        var scenarioStartedAtUtc = DateTime.UtcNow;

        // Ebben tároljuk az utoljára létrehozott eseményt újraküldéshez.
        SimulationEvent? previousEvent = null;

        try
        {
            foreach (var step in scenario.Steps)
            {
                await Task.Delay(TimeSpan.FromSeconds(step.DelaySeconds));

                EventPublishResult result;

                if (step.RawJson is not null)
                {
                    if (step.RepeatPreviousEvent)
                    {
                        throw new InvalidOperationException(
                            $"Scenario '{scenario.Id}' cannot use RawJson and RepeatPreviousEvent in the same step.");
                    }

                    // Raw lépés után nincs SimulationEvent példány, amit az ismétlő lépés használhatna.
                    previousEvent = null;

                    _logger.LogInformation(
                        "Raw JSON event from scenario {ScenarioId} is being published.",
                        scenario.Id);

                    result = await _publisher.PublishRawAsync(
                        step.RawJson,
                        CancellationToken.None);
                }
                else
                {
                    SimulationEvent simulatedEvent;

                    if (step.RepeatPreviousEvent)
                    {
                        simulatedEvent = previousEvent
                            ?? throw new InvalidOperationException(
                                $"Scenario '{scenario.Id}' cannot repeat an event before one has been created.");
                    }
                    else
                    {
                        simulatedEvent = new SimulationEvent
                        {
                            CorrelationKey = step.CorrelationKey,
                            ServiceCode = step.ServiceCode,
                            EventType = step.EventType,
                            Severity = step.Severity,
                            OccurredAtUtc = step.OccurredAtUtc
                                ?? (step.OccurredAtOffsetSeconds is int offsetSeconds
                                    ? scenarioStartedAtUtc.AddSeconds(offsetSeconds)
                                    : DateTime.UtcNow),
                            Summary = step.Summary,
                            Payload = step.Payload
                        };

                        previousEvent = simulatedEvent;
                    }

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