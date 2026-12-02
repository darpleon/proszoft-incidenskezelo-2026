using incidenskezelo_backend.Models.Incident.Changes;
using incidenskezelo_backend.Models.Incident.Comments;

namespace incidenskezelo_backend.Models.Incident;

public record CreateIncidentRequest(
    string Title,
    string Description,
    IncidentPriority Priority,
    int? AssigneeUserId = null,
    List<long>? EventIds = null);

public record IncidentQuery
{
    public List<string> Status { get; init; } = [];

    public List<string> Priority { get; init; } = [];

    public List<string> Service { get; init; } = [];

    public string? Assignee { get; init; }

    public DateTime? From { get; init; }

    public DateTime? To { get; init; }

    public string? Q { get; init; }
}

public record TransitionRequest(IncidentStatus Status, int? ExpectedRevision);

public record CreateCommentRequest(string Body);

public record UpdateCommentRequest(string Body, int? ExpectedRevision);

public record UpdateTitleRequest(string Title, int? ExpectedRevision);

public record UpdateDescriptionRequest(string Description, int? ExpectedRevision);

public record UpdatePriorityRequest(IncidentPriority Priority, int? ExpectedRevision);

public record UpdateAssigneeRequest(int? AssigneeUserId, int? ExpectedRevision);

public record LinkEventsRequest(List<long>? EventIds);

public record LinkedEventConflict(long EventId, Guid IncidentId, string? LinkedBy, DateTime? LinkedAtUtc);

public record IncidentRevisions(int Title, int Description, int Priority, int Status, int Assignee)
{
    public static IncidentRevisions From(Incident incident) =>
        new(incident.TitleRevision, incident.DescriptionRevision, incident.PriorityRevision, incident.StatusRevision, incident.AssigneeRevision);
}

public record AffectedServiceResponse(string Code, string Name);

public record IncidentResponse(
    Guid Id,
    string Title,
    string Description,
    IncidentStatus Status,
    IncidentPriority Priority,
    int? AssigneeUserId,
    string? AssigneeName,
    DateTime CreatedAtUtc,
    DateTime UpdatedAtUtc,
    DateTime? ClosedAtUtc,
    IncidentRevisions Revisions,
    List<AffectedServiceResponse> AffectedServices)
{
    public static IncidentResponse From(Incident incident)
    {
        DateTime? closedAt = incident.Status is IncidentStatus.Resolved or IncidentStatus.Declined
            ? incident.StatusHistory.Last(c => c.NewValue == incident.Status).OccurredAtUtc
            : null;

        return new IncidentResponse(
            incident.PublicId,
            incident.Title,
            incident.Description,
            incident.Status,
            incident.Priority,
            incident.AssigneeUserId,
            incident.Assignee?.Name,
            incident.Creation.OccurredAtUtc,
            LatestChangeUtc(incident),
            closedAt,
            IncidentRevisions.From(incident),
            AffectedServicesOf(incident));
    }

    private static List<AffectedServiceResponse> AffectedServicesOf(Incident incident)
    {
        return incident.Events
            .Where(evt => evt.Service is not null)
            .OrderBy(evt => evt.EventId)
            .Select(evt => evt.Service)
            .DistinctBy(service => service.ServiceId)
            .Select(service => new AffectedServiceResponse(service.Code, service.Name))
            .ToList();
    }

    private static DateTime LatestChangeUtc(Incident incident)
    {
        IEnumerable<IncidentChange>[] streams =
        [
            incident.StatusHistory,
            incident.TitleHistory,
            incident.DescriptionHistory,
            incident.PriorityHistory,
            incident.AssigneeHistory
        ];

        return streams.SelectMany(s => s)
            .Select(c => c.OccurredAtUtc)
            .Append(incident.Creation.OccurredAtUtc)
            .Max();
    }
}

public record IncidentChangeResponse(
    string Kind,
    DateTime OccurredAtUtc,
    string? OldValue,
    string? NewValue,
    int? ActorUserId,
    string? ActorName,
    int? CommentIndex = null);

public record IncidentCommentResponse(
    int CommentIndex,
    string Body,
    DateTime CreatedAtUtc,
    int? ActorUserId,
    string? ActorName,
    DateTime? EditedAtUtc,
    int BodyRevision)
{
    public static IncidentCommentResponse From(IncidentComment comment)
    {
        return new IncidentCommentResponse(
            comment.CommentIndex,
            comment.Body,
            comment.Creation.OccurredAtUtc,
            comment.Creation.ActorUserId,
            comment.Creation.Actor?.Name,
            comment.BodyHistory.Count == 0 ? null : comment.BodyHistory.Max(change => change.OccurredAtUtc),
            comment.BodyRevision);
    }
}

public record PreviousIncidentSearchResult(
    Guid Id,
    string Title,
    string Description,
    IncidentStatus Status,
    IncidentPriority Priority,
    DateTime CreatedAtUtc);
