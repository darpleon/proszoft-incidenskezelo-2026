using incidenskezelo_backend.Data;
using incidenskezelo_backend.Models;
using incidenskezelo_backend.Models.Incident;
using incidenskezelo_backend.Models.Incident.Changes;
using incidenskezelo_backend.Models.Incident.Comments;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using System.Linq.Expressions;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace incidenskezelo_backend.Services;

public class IncidentService(AppDbContext context, TimeProvider timeProvider) : IIncidentService
{
    private const int MaxSaveAttempts = 3;
    private const int MaxCommentIndexAttempts = 3;

    private const string EventsUnavailableMessage = "Some events were not found or are already linked to an incident.";

    public async Task<List<IncidentResponse>> GetAllAsync(IncidentQuery query, CancellationToken ct)
    {
        var incidents = await FilterAsync(context.Incidents.AsNoTracking(), query, ct);

        return await incidents
            .Include(i => i.Creation)
            .Include(i => i.StatusHistory)
            .Include(i => i.TitleHistory)
            .Include(i => i.DescriptionHistory)
            .Include(i => i.PriorityHistory)
            .Include(i => i.AssigneeHistory)
            .Include(i => i.Assignee)
            .Include(i => i.Events).ThenInclude(evt => evt.Service)
            .OrderByDescending(i => i.Creation.OccurredAtUtc)
            .Select(i => IncidentResponse.From(i))
            .ToListAsync(ct);
    }

    private async Task<IQueryable<Incident>> FilterAsync(IQueryable<Incident> incidents, IncidentQuery query, CancellationToken ct)
    {
        var statuses = ParseNames<IncidentStatus>(query.Status, "status");
        var priorities = ParseNames<IncidentPriority>(query.Priority, "priority");
        var serviceIds = await FindServiceIdsAsync(query.Service, ct);
        var from = AsUtc(query.From);
        var to = AsUtc(query.To);

        if (from > to)
        {
            throw new ArgumentException("The 'from' time must be before the 'to' time.");
        }

        if (statuses.Count > 0)
        {
            incidents = incidents.Where(i => statuses.Contains(i.Status));
        }

        if (priorities.Count > 0)
        {
            incidents = incidents.Where(i => priorities.Contains(i.Priority));
        }

        if (serviceIds.Count > 0)
        {
            incidents = incidents.Where(i => i.Events.Any(e => serviceIds.Contains(e.ServiceId)));
        }

        if (from is not null)
        {
            incidents = incidents.Where(i => i.Creation.OccurredAtUtc >= from);
        }

        if (to is not null)
        {
            incidents = incidents.Where(i => i.Creation.OccurredAtUtc <= to);
        }

        if (!string.IsNullOrWhiteSpace(query.Q))
        {
            var text = query.Q.Trim();
            incidents = incidents.Where(i => i.Title.Contains(text));
        }

        return FilterAssignee(incidents, query.Assignee);
    }

    private static IQueryable<Incident> FilterAssignee(IQueryable<Incident> incidents, string? assignee)
    {
        if (string.IsNullOrWhiteSpace(assignee))
        {
            return incidents;
        }

        if (assignee == "none")
        {
            return incidents.Where(i => i.AssigneeUserId == null);
        }

        if (int.TryParse(assignee, out var userId))
        {
            return incidents.Where(i => i.AssigneeUserId == userId);
        }

        throw new ArgumentException($"Unknown assignee '{assignee}'. Use a user id or 'none'.");
    }

    private async Task<List<int>> FindServiceIdsAsync(List<string> codes, CancellationToken ct)
    {
        if (codes.Count == 0)
        {
            return [];
        }

        var services = await context.Services.AsNoTracking()
            .Where(s => codes.Contains(s.Code))
            .Select(s => new { s.ServiceId, s.Code })
            .ToListAsync(ct);

        var unknown = codes.FirstOrDefault(code => services.All(s => s.Code != code));

        if (unknown is not null)
        {
            throw new ArgumentException($"Unknown service code '{unknown}'.");
        }

        return services.Select(s => s.ServiceId).ToList();
    }

    private static List<TEnum> ParseNames<TEnum>(List<string> values, string field) where TEnum : struct, Enum
    {
        var result = new List<TEnum>();

        foreach (var value in values)
        {
            if (!Enum.TryParse(value, ignoreCase: true, out TEnum parsed)
                || !Enum.GetNames<TEnum>().Contains(value, StringComparer.OrdinalIgnoreCase))
            {
                throw new ArgumentException($"Unknown {field} '{value}'.");
            }

            result.Add(parsed);
        }

        return result;
    }

    private static DateTime? AsUtc(DateTime? value)
    {
        if (value is not { } time)
        {
            return null;
        }

        return time.Kind == DateTimeKind.Unspecified
            ? DateTime.SpecifyKind(time, DateTimeKind.Utc)
            : time.ToUniversalTime();
    }

    public async Task<IncidentResponse?> GetByIdAsync(Guid id, CancellationToken ct)
    {
        return await context.Incidents.AsNoTracking()
            .Where(i => i.PublicId == id)
            .Include(i => i.Creation)
            .Include(i => i.StatusHistory)
            .Include(i => i.TitleHistory)
            .Include(i => i.DescriptionHistory)
            .Include(i => i.PriorityHistory)
            .Include(i => i.AssigneeHistory)
            .Include(i => i.Assignee)
            .Include(i => i.Events).ThenInclude(evt => evt.Service)
            .Select(i => IncidentResponse.From(i))
            .FirstOrDefaultAsync(ct);
    }
    private static Expression<Func<Incident, bool>> BuildSearchPredicate(
    IReadOnlyCollection<string> terms)
    {
        var incident = Expression.Parameter(typeof(Incident), "i");
        var title = Expression.Property(incident, nameof(Incident.Title));
        var description = Expression.Property(incident, nameof(Incident.Description));
        var containsMethod = typeof(string).GetMethod(
            nameof(string.Contains),
            [typeof(string)])!;

        Expression body = Expression.Constant(false);

        foreach (var term in terms)
        {
            var value = Expression.Constant(term);

            var matchesTitle = Expression.Call(title, containsMethod, value);
            var matchesDescription = Expression.Call(description, containsMethod, value);

            body = Expression.OrElse(
                body,
                Expression.OrElse(matchesTitle, matchesDescription));
        }

        return Expression.Lambda<Func<Incident, bool>>(body, incident);
    }

    public async Task<List<PreviousIncidentSearchResult>> SearchPreviousAsync(
    Guid excludeIncidentId,
    string query,
    int limit,
    CancellationToken ct)
    {
        var terms = Regex.Matches(query, @"[\p{L}\p{N}]+")
            .Cast<Match>()
            .Select(match => match.Value)
            .Where(term => term.Length >= 2)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Take(8)
            .ToArray();

        if (terms.Length == 0)
        {
            return [];
        }

        var predicate = BuildSearchPredicate(terms);

        var candidates = await context.Incidents
            .AsNoTracking()
            .Where(i => i.PublicId != excludeIncidentId)
            .Where(predicate)
            .OrderByDescending(i => i.Creation.OccurredAtUtc)
            .Take(100)
            .Select(i => new PreviousIncidentSearchResult(
                i.PublicId,
                i.Title,
                i.Description,
                i.Status,
                i.Priority,
                i.Creation.OccurredAtUtc))
            .ToListAsync(ct);

        return candidates
            .Select(incident => new
            {
                Incident = incident,
                MatchCount = terms.Count(term =>
                    incident.Title.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                    incident.Description.Contains(term, StringComparison.OrdinalIgnoreCase))
            })
            .OrderByDescending(item => item.MatchCount)
            .ThenByDescending(item => item.Incident.CreatedAtUtc)
            .Take(limit)
            .Select(item => item.Incident)
            .ToList();
    }

    public async Task<IncidentResponse> CreateAsync(CreateIncidentRequest request, int actorUserId, CancellationToken ct)
    {
        var changeContext = NewContext(actorUserId);
        var assignee = await FindAssigneeAsync(request.AssigneeUserId, ct);
        var events = await FindUnlinkedEventsAsync(request.EventIds ?? [], ct);

        var incident = Incident.Create(request.Title, request.Description, request.Priority, changeContext);
        incident.UpdateAssignee(assignee, changeContext);
        incident.LinkEvents(events, changeContext);
        context.Incidents.Add(incident);

        try
        {
            await context.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            throw new ArgumentException(EventsUnavailableMessage);
        }

        return IncidentResponse.From(incident);
    }

    public Task<IncidentResponse?> TransitionAsync(Guid id, IncidentStatus status, int expectedRevision, int actorUserId, CancellationToken ct)
    {
        return ApplyAsync(id, actorUserId, (incident, context) =>
        {
            DemandRevision(incident, "status", expectedRevision, incident.StatusRevision, incident.Status.ToString(), incident.StatusHistory);
            incident.TransitionTo(status, context);
        }, ct);
    }

    public Task<IncidentResponse?> UpdateTitleAsync(Guid id, string title, int expectedRevision, int actorUserId, CancellationToken ct)
    {
        return ApplyAsync(id, actorUserId, (incident, context) =>
        {
            DemandRevision(incident, "title", expectedRevision, incident.TitleRevision, incident.Title, incident.TitleHistory);
            incident.UpdateTitle(title, context);
        }, ct);
    }

    public Task<IncidentResponse?> UpdateDescriptionAsync(Guid id, string description, int expectedRevision, int actorUserId, CancellationToken ct)
    {
        return ApplyAsync(id, actorUserId, (incident, context) =>
        {
            DemandRevision(incident, "description", expectedRevision, incident.DescriptionRevision, incident.Description, incident.DescriptionHistory);
            incident.UpdateDescription(description, context);
        }, ct);
    }

    public Task<IncidentResponse?> UpdatePriorityAsync(Guid id, IncidentPriority priority, int expectedRevision, int actorUserId, CancellationToken ct)
    {
        return ApplyAsync(id, actorUserId, (incident, context) =>
        {
            DemandRevision(incident, "priority", expectedRevision, incident.PriorityRevision, incident.Priority.ToString(), incident.PriorityHistory);
            incident.UpdatePriority(priority, context);
        }, ct);
    }

    public Task<IncidentResponse?> UpdateAssigneeAsync(Guid id, int? assigneeUserId, int expectedRevision, int actorUserId, CancellationToken ct)
    {
        return ApplyAsync(id, actorUserId, async (incident, context) =>
        {
            var assignee = await FindAssigneeAsync(assigneeUserId, ct);
            DemandRevision(incident, "assignee", expectedRevision, incident.AssigneeRevision, incident.AssigneeUserId?.ToString() ?? "", incident.AssigneeHistory);
            incident.UpdateAssignee(assignee, context);
        }, ct);
    }

    public async Task<IncidentCommentResponse?> AddCommentAsync(Guid id, string body, int actorUserId, CancellationToken ct)
    {
        var incident = await context.Incidents.FirstOrDefaultAsync(i => i.PublicId == id, ct);

        if (incident is null)
        {
            return null;
        }

        var comment = await AllocateCommentAsync(incident, body, actorUserId, ct);

        await context.Entry(comment.Creation).Reference(creation => creation.Actor).LoadAsync(ct);
        return IncidentCommentResponse.From(comment);
    }

    public async Task<List<IncidentCommentResponse>?> GetCommentsAsync(Guid id, CancellationToken ct)
    {
        var incidentId = await FindIncidentIdAsync(id, ct);

        if (incidentId is null)
        {
            return null;
        }

        return await context.IncidentComments.AsNoTracking()
            .Where(c => c.IncidentId == incidentId)
            .OrderBy(c => c.CommentIndex)
            .Include(c => c.Creation)
                .ThenInclude(creation => creation.Actor!)
            .Include(c => c.BodyHistory)
            .Select(c => IncidentCommentResponse.From(c))
            .ToListAsync(ct);
    }

    public async Task<IncidentCommentResponse?> GetCommentAsync(Guid id, int commentIndex, CancellationToken ct)
    {
        var comment = await FindCommentAsync(id, commentIndex, ct);

        return comment is null ? null : IncidentCommentResponse.From(comment);
    }

    public async Task<IncidentCommentResponse?> UpdateCommentBodyAsync(Guid id, int commentIndex, string body, int expectedRevision, int actorUserId, CancellationToken ct)
    {
        var comment = await context.IncidentComments
            .Include(c => c.Creation)
                .ThenInclude(creation => creation.Actor!)
            .Include(c => c.BodyHistory)
                .ThenInclude(change => change.Actor!)
            .FirstOrDefaultAsync(c => c.Incident.PublicId == id && c.CommentIndex == commentIndex, ct);

        if (comment is null)
        {
            return null;
        }

        DemandCreator(comment, actorUserId);
        DemandBodyRevision(comment, expectedRevision);

        if (comment.UpdateBody(body, NewContext(actorUserId)))
        {
            await context.SaveChangesAsync(ct);
        }

        return IncidentCommentResponse.From(comment);
    }

    private async Task<IncidentComment> AllocateCommentAsync(Incident incident, string body, int actorUserId, CancellationToken ct)
    {
        for (var attempt = 1; ; attempt++)
        {
            var comment = new IncidentComment(incident, await NextCommentIndexAsync(incident.IncidentId, ct), body, NewContext(actorUserId));
            context.IncidentComments.Add(comment);

            try
            {
                await context.SaveChangesAsync(ct);
                return comment;
            }
            catch (DbUpdateException ex) when (IsDuplicateIndexViolation(ex) && attempt < MaxCommentIndexAttempts)
            {
                context.IncidentComments.Remove(comment);
            }
        }
    }

    private async Task<int> NextCommentIndexAsync(int incidentId, CancellationToken ct)
    {
        var max = await context.IncidentComments
            .Where(c => c.IncidentId == incidentId)
            .MaxAsync(c => (int?)c.CommentIndex, ct);

        return max + 1 ?? 1;
    }

    private async Task<IncidentComment?> FindCommentAsync(Guid id, int commentIndex, CancellationToken ct)
    {
        return await context.IncidentComments
            .AsNoTracking()
            .Include(c => c.Creation)
                .ThenInclude(creation => creation.Actor!)
            .Include(c => c.BodyHistory)
            .FirstOrDefaultAsync(c => c.Incident.PublicId == id && c.CommentIndex == commentIndex, ct);
    }

    private async Task<int?> FindIncidentIdAsync(Guid id, CancellationToken ct)
    {
        return await context.Incidents.AsNoTracking()
            .Where(i => i.PublicId == id)
            .Select(i => (int?)i.IncidentId)
            .FirstOrDefaultAsync(ct);
    }

    private static void DemandCreator(IncidentComment comment, int actorUserId)
    {
        if (comment.Creation.ActorUserId != actorUserId)
        {
            throw new CommentCreatorOnlyException(comment.CommentIndex);
        }
    }

    private static void DemandBodyRevision(IncidentComment comment, int expectedRevision)
    {
        if (expectedRevision == comment.BodyRevision)
        {
            return;
        }

        var latest = comment.BodyHistory
            .OrderBy(change => change.OccurredAtUtc)
            .ThenBy(change => change.ChangeId)
            .LastOrDefault();

        throw new CommentRevisionConflictException(
            comment.CommentIndex, comment.BodyRevision, comment.Body, latest?.Actor?.Name, latest?.OccurredAtUtc);
    }

    private static bool IsDuplicateIndexViolation(DbUpdateException exception)
    {
        return exception.InnerException is SqlException { Number: 2601 or 2627 };
    }

    private Task<IncidentResponse?> ApplyAsync(Guid id, int actorUserId, Action<Incident, ChangeContext> update, CancellationToken ct)
    {
        return ApplyAsync(id, actorUserId, (incident, context) =>
        {
            update(incident, context);
            return Task.CompletedTask;
        }, ct);
    }

    private async Task<IncidentResponse?> ApplyAsync(Guid id, int actorUserId, Func<Incident, ChangeContext, Task> update, CancellationToken ct)
    {
        for (var attempt = 1; ; attempt++)
        {
            var incident = await LoadWithHistoryAsync(id, ct);

            if (incident is null)
            {
                return null;
            }

            await update(incident, NewContext(actorUserId));

            try
            {
                await context.SaveChangesAsync(ct);
                return IncidentResponse.From(incident);
            }
            catch (DbUpdateConcurrencyException) when (attempt < MaxSaveAttempts)
            {
                context.ChangeTracker.Clear();
            }
        }
    }

    private async Task<User?> FindAssigneeAsync(int? assigneeUserId, CancellationToken ct)
    {
        if (assigneeUserId is null)
        {
            return null;
        }

        var assignee = await context.Users.FirstOrDefaultAsync(
            user => user.UserId == assigneeUserId && user.IsActive && user.Role != UserRole.Pending, ct);

        return assignee ?? throw new ArgumentException("The assignee must be an active operator or admin.");
    }

    public async Task<bool> LinkEventsAsync(Guid id, List<long> eventIds, int actorUserId, CancellationToken ct)
    {
        var distinctIds = eventIds.Distinct().ToList();

        if (distinctIds.Count == 0)
        {
            throw new ArgumentException("Select at least one event.");
        }

        var incident = await context.Incidents.FirstOrDefaultAsync(i => i.PublicId == id, ct);

        if (incident is null)
        {
            return false;
        }

        var events = await context.Events
            .Where(evt => distinctIds.Contains(evt.EventId))
            .ToListAsync(ct);

        if (events.Count != distinctIds.Count)
        {
            throw new ArgumentException("Some events were not found.");
        }

        if (events.Any(evt => evt.IncidentId is not null))
        {
            throw await AlreadyLinkedAsync(distinctIds, ct);
        }

        incident.LinkEvents(events, NewContext(actorUserId));

        try
        {
            await context.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            context.ChangeTracker.Clear();
            throw await AlreadyLinkedAsync(distinctIds, ct);
        }

        return true;
    }

    private async Task<EventsAlreadyLinkedException> AlreadyLinkedAsync(List<long> eventIds, CancellationToken ct)
    {
        var conflicts = await context.Events.AsNoTracking()
            .Where(evt => eventIds.Contains(evt.EventId) && evt.IncidentId != null)
            .Select(evt => new LinkedEventConflict(
                evt.EventId,
                context.Incidents.Where(i => i.IncidentId == evt.IncidentId).Select(i => i.PublicId).First(),
                context.IncidentEventLinks
                    .Where(link => link.EventId == evt.EventId)
                    .OrderByDescending(link => link.OccurredAtUtc)
                    .Select(link => link.Actor != null ? link.Actor.Name : null)
                    .FirstOrDefault(),
                context.IncidentEventLinks
                    .Where(link => link.EventId == evt.EventId)
                    .OrderByDescending(link => link.OccurredAtUtc)
                    .Select(link => (DateTime?)link.OccurredAtUtc)
                    .FirstOrDefault()))
            .ToListAsync(ct);

        return new EventsAlreadyLinkedException(conflicts);
    }

    private async Task<List<Event>> FindUnlinkedEventsAsync(List<long> eventIds, CancellationToken ct)
    {
        var distinctIds = eventIds.Distinct().ToList();
        var events = await context.Events
            .Include(evt => evt.Service)
            .Where(evt => distinctIds.Contains(evt.EventId) && evt.IncidentId == null)
            .ToListAsync(ct);

        if (events.Count != distinctIds.Count)
        {
            throw new ArgumentException(EventsUnavailableMessage);
        }

        return events;
    }

    private ChangeContext NewContext(int actorUserId)
    {
        return new ChangeContext(timeProvider.GetUtcNow().UtcDateTime, actorUserId);
    }

    private static void DemandRevision(Incident incident, string field, int expected, int current, string currentValue, IEnumerable<IncidentChange> history)
    {
        if (expected == current)
        {
            return;
        }

        var latest = history
            .OrderBy(change => change.OccurredAtUtc)
            .ThenBy(change => change.Id)
            .LastOrDefault();

        throw new RevisionConflictException(
            field, current, currentValue, IncidentRevisions.From(incident), latest?.Actor?.Name, latest?.OccurredAtUtc);
    }

    private Task<Incident?> LoadWithHistoryAsync(Guid id, CancellationToken ct)
    {
        return context.Incidents
            .Include(i => i.Creation)
            .Include(i => i.StatusHistory).ThenInclude(c => c.Actor)
            .Include(i => i.TitleHistory).ThenInclude(c => c.Actor)
            .Include(i => i.DescriptionHistory).ThenInclude(c => c.Actor)
            .Include(i => i.PriorityHistory).ThenInclude(c => c.Actor)
            .Include(i => i.AssigneeHistory).ThenInclude(c => c.Actor)
            .Include(i => i.Assignee)
            .Include(i => i.Events).ThenInclude(evt => evt.Service)
            .FirstOrDefaultAsync(i => i.PublicId == id, ct);
    }

    public async Task<List<IncidentChangeResponse>?> GetHistoryAsync(Guid id, CancellationToken ct)
    {
        var incidentId = await FindIncidentIdAsync(id, ct);

        if (incidentId is null)
        {
            return null;
        }

        var created = await context.IncidentCreations.AsNoTracking()
            .Where(c => c.IncidentId == incidentId)
            .Select(c => new IncidentChangeResponse("created", c.OccurredAtUtc, null, null, c.ActorUserId, c.Actor != null ? c.Actor.Name : null, null))
            .ToListAsync(ct);

        var comments = await context.IncidentCommentCreations.AsNoTracking()
            .Where(c => c.Comment.IncidentId == incidentId)
            .OrderBy(c => c.OccurredAtUtc)
            .ThenBy(c => c.Comment.CommentIndex)
            .Select(c => new IncidentChangeResponse("comment", c.OccurredAtUtc, null, null, c.ActorUserId, c.Actor != null ? c.Actor.Name : null, c.Comment.CommentIndex))
            .ToListAsync(ct);

        var commentEdits = await context.IncidentCommentBodyChanges.AsNoTracking()
            .Where(c => c.Comment.IncidentId == incidentId)
            .OrderBy(c => c.OccurredAtUtc)
            .ThenBy(c => c.Comment.CommentIndex)
            .Select(c => new IncidentChangeResponse("comment", c.OccurredAtUtc, c.OldBody, c.NewBody, c.ActorUserId, c.Actor != null ? c.Actor.Name : null, c.Comment.CommentIndex))
            .ToListAsync(ct);

        var status = await MapKindAsync(context.IncidentStatusChanges.AsNoTracking().Where(c => c.IncidentId == incidentId), "status", ct);
        var title = await MapKindAsync(context.IncidentTitleChanges.AsNoTracking().Where(c => c.IncidentId == incidentId), "title", ct);
        var description = await MapKindAsync(context.IncidentDescriptionChanges.AsNoTracking().Where(c => c.IncidentId == incidentId), "description", ct);
        var priority = await MapKindAsync(context.IncidentPriorityChanges.AsNoTracking().Where(c => c.IncidentId == incidentId), "priority", ct);
        var assignee = await context.IncidentAssigneeChanges.AsNoTracking()
            .Where(c => c.IncidentId == incidentId)
            .Select(c => new IncidentChangeResponse(
                "assignee",
                c.OccurredAtUtc,
                context.Users.Where(user => user.UserId == c.OldValue).Select(user => user.Name).FirstOrDefault(),
                context.Users.Where(user => user.UserId == c.NewValue).Select(user => user.Name).FirstOrDefault(),
                c.ActorUserId,
                c.Actor != null ? c.Actor.Name : null,
                null))
            .ToListAsync(ct);
        var eventLinks = await context.IncidentEventLinks.AsNoTracking()
            .Where(c => c.IncidentId == incidentId)
            .OrderBy(c => c.Id)
            .Select(c => new IncidentChangeResponse("eventLinked", c.OccurredAtUtc, null, c.EventId.ToString(), c.ActorUserId, c.Actor != null ? c.Actor.Name : null))
            .ToListAsync(ct);
        var analyses = await MapAnalysesAsync(incidentId.Value, ct);

        return created
            .Concat(comments)
            .Concat(commentEdits)
            .Concat(status)
            .Concat(title)
            .Concat(description)
            .Concat(priority)
            .Concat(assignee)
            .Concat(eventLinks)
            .Concat(analyses)
            .OrderBy(e => e.OccurredAtUtc)
            .ToList();
    }

    private async Task<List<IncidentChangeResponse>> MapAnalysesAsync(int incidentId, CancellationToken ct)
    {
        var rows = await context.StoredIncidentAnalyses.AsNoTracking()
            .Where(analysis => analysis.IncidentId == incidentId)
            .OrderBy(analysis => analysis.AnalysisId)
            .Select(analysis => new
            {
                analysis.AnalyzedAtUtc,
                analysis.ResultJson,
                analysis.RequestedByUserId,
                RequesterName = context.Users.Where(user => user.UserId == analysis.RequestedByUserId).Select(user => user.Name).FirstOrDefault()
            })
            .ToListAsync(ct);

        return rows
            .Select(r => new IncidentChangeResponse("aiAnalysis", r.AnalyzedAtUtc, null, ReadModel(r.ResultJson), r.RequestedByUserId, r.RequesterName))
            .ToList();
    }

    private static string? ReadModel(string resultJson)
    {
        using var json = JsonDocument.Parse(resultJson);
        return json.RootElement.TryGetProperty("model", out var model) ? model.GetString() : null;
    }

    private static async Task<List<IncidentChangeResponse>> MapKindAsync<T>(
        IQueryable<IncidentChange<T>> changes, string kind, CancellationToken ct)
    {
        var rows = await changes
            .OrderBy(c => c.OccurredAtUtc)
            .ThenBy(c => c.Id)
            .Select(c => new { c.OccurredAtUtc, c.OldValue, c.NewValue, c.ActorUserId, ActorName = c.Actor != null ? c.Actor.Name : null })
            .ToListAsync(ct);

        return rows
            .Select(r => new IncidentChangeResponse(kind, r.OccurredAtUtc, r.OldValue?.ToString(), r.NewValue?.ToString(), r.ActorUserId, r.ActorName, null))
            .ToList();
    }
}
