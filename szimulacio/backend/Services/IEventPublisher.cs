using backend.Models;

namespace backend.Services;

public enum EventPublishStatus
{
    Published,
    Failed,
}

public record EventPublishResult(EventPublishStatus Status, string? Error = null)
{
    public bool IsPublished => Status == EventPublishStatus.Published;
}

public interface IEventPublisher
{
    Task<EventPublishResult> PublishAsync(
        SimulationEvent simulatedEvent,
        CancellationToken cancellationToken);
    Task<EventPublishResult> PublishRawAsync(
        string rawJson,
        CancellationToken cancellationToken)
    {
        return Task.FromResult(
            new EventPublishResult(
                EventPublishStatus.Failed,
                "Raw JSON publishing is not supported by this publisher."));
    }
}