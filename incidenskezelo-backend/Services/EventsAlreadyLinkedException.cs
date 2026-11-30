using incidenskezelo_backend.Models.Incident;

namespace incidenskezelo_backend.Services;

public sealed class EventsAlreadyLinkedException(List<LinkedEventConflict> events)
    : Exception("Some events are already linked to an incident. Nothing was linked.")
{
    public List<LinkedEventConflict> Events { get; } = events;
}
