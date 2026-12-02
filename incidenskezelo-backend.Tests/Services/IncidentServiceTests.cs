using incidenskezelo_backend.Data;
using incidenskezelo_backend.Models;
using incidenskezelo_backend.Models.AI;
using incidenskezelo_backend.Models.Incident;
using incidenskezelo_backend.Services;
using incidenskezelo_backend.Tests.Helpers;

namespace incidenskezelo_backend.Tests.Services;

[TestClass]
public class IncidentServiceTests
{
    private AppDbContext _dbContext = null!;
    private IncidentService _incidentService = null!;
    private ManualTimeProvider _clock = null!;
    private User _operator = null!;


    [TestInitialize]
    public void Setup()
    {
        _dbContext = TestDbContextFactory.Create();
        _clock = new ManualTimeProvider();
        _incidentService = new IncidentService(_dbContext, _clock);
        _operator = AddUser("Kovács Anna", UserRole.Operator);
    }


    [TestCleanup]
    public void Cleanup()
    {
        _dbContext.Dispose();
    }


    [TestMethod]
    public async Task CreateAsync_WithActor_StoresActorOnCreation()
    {
        var incident = await CreateIncidentAsync();

        var history = await _incidentService.GetHistoryAsync(incident.Id, CancellationToken.None);

        var created = history!.Single();
        Assert.AreEqual("created", created.Kind);
        Assert.AreEqual(_operator.UserId, created.ActorUserId);
        Assert.AreEqual("Kovács Anna", created.ActorName);
    }


    [TestMethod]
    public async Task UpdateAssigneeAsync_ValidUser_SetsAssigneeAndHistory()
    {
        var incident = await CreateIncidentAsync();

        var result = await _incidentService.UpdateAssigneeAsync(incident.Id, _operator.UserId, 0, _operator.UserId, CancellationToken.None);

        Assert.AreEqual(_operator.UserId, result!.AssigneeUserId);
        Assert.AreEqual("Kovács Anna", result.AssigneeName);
        Assert.AreEqual(1, result.Revisions.Assignee);

        var history = await _incidentService.GetHistoryAsync(incident.Id, CancellationToken.None);
        var change = history!.Single(entry => entry.Kind == "assignee");
        Assert.IsNull(change.OldValue);
        Assert.AreEqual("Kovács Anna", change.NewValue);
        Assert.AreEqual(_operator.UserId, change.ActorUserId);
    }


    [TestMethod]
    public async Task UpdateAssigneeAsync_NullAssignee_RemovesAssignee()
    {
        var incident = await CreateIncidentAsync();
        await _incidentService.UpdateAssigneeAsync(incident.Id, _operator.UserId, 0, _operator.UserId, CancellationToken.None);

        var result = await _incidentService.UpdateAssigneeAsync(incident.Id, null, 1, _operator.UserId, CancellationToken.None);

        Assert.IsNull(result!.AssigneeUserId);
        Assert.AreEqual(2, result.Revisions.Assignee);
    }


    [TestMethod]
    [DataRow(UserRole.Pending, true, DisplayName = "pending user")]
    [DataRow(UserRole.Operator, false, DisplayName = "inactive user")]
    public async Task UpdateAssigneeAsync_NotAssignableUser_ThrowsArgumentException(UserRole role, bool isActive)
    {
        var incident = await CreateIncidentAsync();
        var user = AddUser("Tóth Bence", role, isActive);

        await Assert.ThrowsExactlyAsync<ArgumentException>(() =>
            _incidentService.UpdateAssigneeAsync(incident.Id, user.UserId, 0, _operator.UserId, CancellationToken.None));
    }


    [TestMethod]
    public async Task UpdateAssigneeAsync_StaleRevision_ThrowsRevisionConflict()
    {
        var incident = await CreateIncidentAsync();
        await _incidentService.UpdateAssigneeAsync(incident.Id, _operator.UserId, 0, _operator.UserId, CancellationToken.None);

        await Assert.ThrowsExactlyAsync<RevisionConflictException>(() =>
            _incidentService.UpdateAssigneeAsync(incident.Id, null, 0, _operator.UserId, CancellationToken.None));
    }


    [TestMethod]
    public async Task CreateAsync_WithAssigneeAndEvents_LinksBoth()
    {
        var first = AddEvent();
        var second = AddEvent();
        var request = new CreateIncidentRequest("Orders API errors", "POST /orders returns 500.", IncidentPriority.High, _operator.UserId, [first.EventId, second.EventId]);

        var incident = await _incidentService.CreateAsync(request, _operator.UserId, CancellationToken.None);

        Assert.AreEqual(_operator.UserId, incident.AssigneeUserId);
        Assert.AreEqual(2, _dbContext.Events.Count(evt => evt.IncidentId != null));

        var history = await _incidentService.GetHistoryAsync(incident.Id, CancellationToken.None);
        Assert.AreEqual(1, history!.Count(entry => entry.Kind == "assignee"));
    }


    [TestMethod]
    public async Task CreateAsync_WithEvents_LogsEventLinks()
    {
        var first = AddEvent();
        var second = AddEvent();

        var incident = await CreateIncidentAsync("Orders API errors", eventIds: [first.EventId, second.EventId]);

        var history = await _incidentService.GetHistoryAsync(incident.Id, CancellationToken.None);
        var links = history!.Where(entry => entry.Kind == "eventLinked").ToList();
        CollectionAssert.AreEquivalent(
            new[] { first.EventId.ToString(), second.EventId.ToString() },
            links.Select(entry => entry.NewValue).ToArray());
        Assert.IsTrue(links.All(entry => entry.ActorUserId == _operator.UserId));
    }


    [TestMethod]
    public async Task GetHistoryAsync_StoredAnalysis_ReturnsAiAnalysisWithRequester()
    {
        var incident = await CreateIncidentAsync();
        _clock.Advance(TimeSpan.FromMinutes(5));
        _dbContext.StoredIncidentAnalyses.Add(new StoredIncidentAnalysis
        {
            IncidentId = _dbContext.Incidents.Single(i => i.PublicId == incident.Id).IncidentId,
            ResultJson = """{"model":"Qwen3","summary":"Pool is full."}""",
            AnalyzedAtUtc = _clock.GetUtcNow().UtcDateTime,
            RequestedByUserId = _operator.UserId
        });
        await _dbContext.SaveChangesAsync();

        var history = await _incidentService.GetHistoryAsync(incident.Id, CancellationToken.None);

        var analysis = history!.Last();
        Assert.AreEqual("aiAnalysis", analysis.Kind);
        Assert.AreEqual("Qwen3", analysis.NewValue);
        Assert.AreEqual(_operator.UserId, analysis.ActorUserId);
        Assert.AreEqual("Kovács Anna", analysis.ActorName);
    }


    [TestMethod]
    public async Task CreateAsync_EventAlreadyLinked_ThrowsArgumentException()
    {
        var linked = AddEvent();
        await _incidentService.CreateAsync(
            new CreateIncidentRequest("First", "First incident.", IncidentPriority.Low, EventIds: [linked.EventId]),
            _operator.UserId,
            CancellationToken.None);

        await Assert.ThrowsExactlyAsync<ArgumentException>(() => _incidentService.CreateAsync(
            new CreateIncidentRequest("Second", "Second incident.", IncidentPriority.Low, EventIds: [linked.EventId]),
            _operator.UserId,
            CancellationToken.None));
        Assert.AreEqual(1, _dbContext.Incidents.Count());
    }


    [TestMethod]
    public async Task CreateAsync_UnknownEvent_ThrowsArgumentException()
    {
        var request = new CreateIncidentRequest("Orders API errors", "POST /orders returns 500.", IncidentPriority.High, EventIds: [999]);

        await Assert.ThrowsExactlyAsync<ArgumentException>(() =>
            _incidentService.CreateAsync(request, _operator.UserId, CancellationToken.None));
        Assert.AreEqual(0, _dbContext.Incidents.Count());
    }


    [TestMethod]
    public async Task LinkEventsAsync_UnlinkedEvents_LinksThemAndLogsHistory()
    {
        var incident = await CreateIncidentAsync();
        var first = AddEvent();
        var second = AddEvent();

        var found = await _incidentService.LinkEventsAsync(incident.Id, [first.EventId, second.EventId], _operator.UserId, CancellationToken.None);

        Assert.IsTrue(found);
        var history = await _incidentService.GetHistoryAsync(incident.Id, CancellationToken.None);
        Assert.AreEqual(2, history!.Count(entry => entry.Kind == "eventLinked"));
        Assert.IsTrue(_dbContext.Events.All(evt => evt.IncidentId != null));
    }


    [TestMethod]
    public async Task LinkEventsAsync_LinkedToOtherIncident_ThrowsWithWhoLinkedIt()
    {
        var evt = AddEvent();
        var other = await CreateIncidentAsync("Other incident", eventIds: [evt.EventId]);
        var incident = await CreateIncidentAsync();

        var conflict = await Assert.ThrowsExactlyAsync<EventsAlreadyLinkedException>(() =>
            _incidentService.LinkEventsAsync(incident.Id, [evt.EventId], _operator.UserId, CancellationToken.None));

        var linked = conflict.Events.Single();
        Assert.AreEqual(evt.EventId, linked.EventId);
        Assert.AreEqual(other.Id, linked.IncidentId);
        Assert.AreEqual("Kovács Anna", linked.LinkedBy);
        Assert.IsNotNull(linked.LinkedAtUtc);
    }


    [TestMethod]
    public async Task LinkEventsAsync_OneEventTaken_LinksNothing()
    {
        var taken = AddEvent();
        var free = AddEvent();
        await CreateIncidentAsync("Other incident", eventIds: [taken.EventId]);
        var incident = await CreateIncidentAsync();

        await Assert.ThrowsExactlyAsync<EventsAlreadyLinkedException>(() =>
            _incidentService.LinkEventsAsync(incident.Id, [taken.EventId, free.EventId], _operator.UserId, CancellationToken.None));

        Assert.IsNull(_dbContext.Events.Single(evt => evt.EventId == free.EventId).IncidentId);
    }


    [TestMethod]
    public async Task LinkEventsAsync_NoEvents_ThrowsArgumentException()
    {
        var incident = await CreateIncidentAsync();

        await Assert.ThrowsExactlyAsync<ArgumentException>(() =>
            _incidentService.LinkEventsAsync(incident.Id, [], _operator.UserId, CancellationToken.None));
    }


    [TestMethod]
    public async Task LinkEventsAsync_UnknownEvent_ThrowsArgumentException()
    {
        var incident = await CreateIncidentAsync();

        await Assert.ThrowsExactlyAsync<ArgumentException>(() =>
            _incidentService.LinkEventsAsync(incident.Id, [999], _operator.UserId, CancellationToken.None));
    }


    [TestMethod]
    public async Task LinkEventsAsync_UnknownIncident_ReturnsFalse()
    {
        var evt = AddEvent();

        var found = await _incidentService.LinkEventsAsync(Guid.NewGuid(), [evt.EventId], _operator.UserId, CancellationToken.None);

        Assert.IsFalse(found);
        Assert.IsNull(_dbContext.Events.Single().IncidentId);
    }


    [TestMethod]
    public async Task GetAllAsync_NoFilter_ReturnsAllNewestFirst()
    {
        await CreateIncidentAsync("Older");
        _clock.Advance(TimeSpan.FromMinutes(5));
        await CreateIncidentAsync("Newer");

        var result = await _incidentService.GetAllAsync(new IncidentQuery(), CancellationToken.None);

        CollectionAssert.AreEqual(new[] { "Newer", "Older" }, result.Select(i => i.Title).ToArray());
    }


    [TestMethod]
    public async Task GetAllAsync_StatusFilter_ReturnsOnlyMatching()
    {
        await CreateIncidentAsync("Still open");
        var investigated = await CreateIncidentAsync("Investigated");
        await _incidentService.TransitionAsync(investigated.Id, IncidentStatus.Investigating, 0, _operator.UserId, CancellationToken.None);

        var result = await _incidentService.GetAllAsync(new IncidentQuery { Status = ["Investigating", "InProgress"] }, CancellationToken.None);

        Assert.AreEqual("Investigated", result.Single().Title);
    }


    [TestMethod]
    public async Task GetAllAsync_PriorityFilter_ReturnsOnlyMatching()
    {
        await CreateIncidentAsync("Critical one", IncidentPriority.Critical);
        await CreateIncidentAsync("Low one", IncidentPriority.Low);

        var result = await _incidentService.GetAllAsync(new IncidentQuery { Priority = ["Critical"] }, CancellationToken.None);

        Assert.AreEqual("Critical one", result.Single().Title);
    }


    [TestMethod]
    public async Task GetAllAsync_ServiceFilter_MatchesLinkedEvents()
    {
        var databaseEvent = AddEvent(serviceId: 1);
        var portalEvent = AddEvent(serviceId: 4);
        await CreateIncidentAsync("Database issue", eventIds: [databaseEvent.EventId]);
        await CreateIncidentAsync("Portal issue", eventIds: [portalEvent.EventId]);
        await CreateIncidentAsync("No events");

        var result = await _incidentService.GetAllAsync(new IncidentQuery { Service = ["postgres-main"] }, CancellationToken.None);

        Assert.AreEqual("Database issue", result.Single().Title);
    }


    [TestMethod]
    public async Task GetByIdAsync_EventsFromSeveralServices_ReturnsEachServiceOnceInLinkOrder()
    {
        var portalEvent = AddEvent(serviceId: 4);
        var databaseEvent = AddEvent(serviceId: 1);
        var secondPortalEvent = AddEvent(serviceId: 4);
        var created = await CreateIncidentAsync(
            "Shared database failure",
            eventIds: [portalEvent.EventId, databaseEvent.EventId, secondPortalEvent.EventId]);

        var incident = await _incidentService.GetByIdAsync(created.Id, CancellationToken.None);

        CollectionAssert.AreEqual(
            new[] { "web-portal", "postgres-main" },
            incident!.AffectedServices.Select(service => service.Code).ToArray());
        Assert.AreEqual("Web portal", incident.AffectedServices[0].Name);
    }


    [TestMethod]
    public async Task GetByIdAsync_NoLinkedEvents_ReturnsNoAffectedServices()
    {
        var created = await CreateIncidentAsync("No events");

        var incident = await _incidentService.GetByIdAsync(created.Id, CancellationToken.None);

        Assert.IsEmpty(incident!.AffectedServices);
    }


    [TestMethod]
    public async Task CreateAsync_WithEvents_ReturnsAffectedServices()
    {
        var databaseEvent = AddEvent(serviceId: 1);

        var incident = await CreateIncidentAsync("Database issue", eventIds: [databaseEvent.EventId]);

        Assert.AreEqual("postgres-main", incident.AffectedServices.Single().Code);
    }


    [TestMethod]
    public async Task UpdateTitleAsync_LinkedEvents_ResponseKeepsAffectedServices()
    {
        var databaseEvent = AddEvent(serviceId: 1);
        var created = await CreateIncidentAsync("Database issue", eventIds: [databaseEvent.EventId]);
        _dbContext.ChangeTracker.Clear();

        var updated = await _incidentService.UpdateTitleAsync(
            created.Id,
            "Database connection lost",
            created.Revisions.Title,
            _operator.UserId,
            CancellationToken.None);

        Assert.AreEqual("postgres-main", updated!.AffectedServices.Single().Code);
    }


    [TestMethod]
    public async Task GetAllAsync_AssigneeFilter_ReturnsOnlyThatUser()
    {
        var other = AddUser("Tóth Bence", UserRole.Operator);
        await CreateIncidentAsync("Mine", assigneeUserId: _operator.UserId);
        await CreateIncidentAsync("Theirs", assigneeUserId: other.UserId);
        await CreateIncidentAsync("Nobody");

        var result = await _incidentService.GetAllAsync(new IncidentQuery { Assignee = _operator.UserId.ToString() }, CancellationToken.None);

        Assert.AreEqual("Mine", result.Single().Title);
    }


    [TestMethod]
    public async Task GetAllAsync_UnassignedFilter_ReturnsOnlyUnassigned()
    {
        await CreateIncidentAsync("Mine", assigneeUserId: _operator.UserId);
        await CreateIncidentAsync("Nobody");

        var result = await _incidentService.GetAllAsync(new IncidentQuery { Assignee = "none" }, CancellationToken.None);

        Assert.AreEqual("Nobody", result.Single().Title);
    }


    [TestMethod]
    public async Task GetAllAsync_CreatedRange_ReturnsOnlyCreatedInside()
    {
        var start = _clock.GetUtcNow().UtcDateTime;
        await CreateIncidentAsync("Before");
        _clock.Advance(TimeSpan.FromHours(2));
        await CreateIncidentAsync("Inside");
        _clock.Advance(TimeSpan.FromHours(2));
        await CreateIncidentAsync("After");

        var query = new IncidentQuery { From = start.AddHours(1), To = start.AddHours(3) };
        var result = await _incidentService.GetAllAsync(query, CancellationToken.None);

        Assert.AreEqual("Inside", result.Single().Title);
    }


    [TestMethod]
    public async Task GetAllAsync_TextSearch_MatchesTitle()
    {
        await CreateIncidentAsync("Orders API latency");
        await CreateIncidentAsync("Disk full");

        var result = await _incidentService.GetAllAsync(new IncidentQuery { Q = "  latency " }, CancellationToken.None);

        Assert.AreEqual("Orders API latency", result.Single().Title);
    }


    [TestMethod]
    public async Task GetAllAsync_CombinedFilters_AppliesAll()
    {
        await CreateIncidentAsync("High and mine", IncidentPriority.High, _operator.UserId);
        await CreateIncidentAsync("High, nobody", IncidentPriority.High);
        await CreateIncidentAsync("Low and mine", IncidentPriority.Low, _operator.UserId);

        var query = new IncidentQuery { Priority = ["High"], Assignee = _operator.UserId.ToString() };
        var result = await _incidentService.GetAllAsync(query, CancellationToken.None);

        Assert.AreEqual("High and mine", result.Single().Title);
    }


    [TestMethod]
    [DataRow("status", DisplayName = "unknown status")]
    [DataRow("priority", DisplayName = "unknown priority")]
    [DataRow("service", DisplayName = "unknown service")]
    [DataRow("assignee", DisplayName = "unknown assignee")]
    public async Task GetAllAsync_UnknownValue_ThrowsArgumentException(string field)
    {
        var query = field switch
        {
            "status" => new IncidentQuery { Status = ["Closed"] },
            "priority" => new IncidentQuery { Priority = ["Urgent"] },
            "service" => new IncidentQuery { Service = ["mail-server"] },
            _ => new IncidentQuery { Assignee = "someone" }
        };

        await Assert.ThrowsExactlyAsync<ArgumentException>(() =>
            _incidentService.GetAllAsync(query, CancellationToken.None));
    }


    [TestMethod]
    public async Task GetAllAsync_FromAfterTo_ThrowsArgumentException()
    {
        var now = _clock.GetUtcNow().UtcDateTime;
        var query = new IncidentQuery { From = now, To = now.AddDays(-1) };

        await Assert.ThrowsExactlyAsync<ArgumentException>(() =>
            _incidentService.GetAllAsync(query, CancellationToken.None));
    }


    // ÚJ TESZT: az új incidens kezdeti állapotát és revízióit ellenőrzi. A létrehozási auditbejegyzést a meglévő CreateAsync_WithActor teszt fedi le.
    [TestMethod]
    public async Task CreateAsync_ValidRequest_CreatesOpenIncidentWithInitialValues()
    {
        var request = new CreateIncidentRequest(
            "Orders API hibák",
            "A POST /orders kérések 500-as hibát adnak.",
            IncidentPriority.High);

        var created = await _incidentService.CreateAsync(
            request,
            _operator.UserId,
            CancellationToken.None);

        Assert.AreEqual(IncidentStatus.Open, created.Status);
        Assert.AreEqual(IncidentPriority.High, created.Priority);
        Assert.AreEqual("Orders API hibák", created.Title);
        Assert.AreEqual(0, created.Revisions.Title);
        Assert.AreEqual(0, created.Revisions.Description);
        Assert.AreEqual(0, created.Revisions.Priority);
        Assert.AreEqual(0, created.Revisions.Status);
        Assert.AreEqual(0, created.Revisions.Assignee);
        Assert.AreEqual(1, _dbContext.Incidents.Count());
    }


    // ÚJ TESZT: megengedett állapotváltáskor módosul az állapot és a revízió, valamint bekerül a változás az incidens előzményeibe.
    [TestMethod]
    public async Task TransitionAsync_AllowedTransition_UpdatesStatusAndHistory()
    {
        var incident = await CreateIncidentAsync();

        var updated = await _incidentService.TransitionAsync(
            incident.Id,
            IncidentStatus.Investigating,
            expectedRevision: 0,
            _operator.UserId,
            CancellationToken.None);

        Assert.IsNotNull(updated);
        Assert.AreEqual(IncidentStatus.Investigating, updated.Status);
        Assert.AreEqual(1, updated.Revisions.Status);

        var history = await _incidentService.GetHistoryAsync(
            incident.Id,
            CancellationToken.None);

        Assert.IsNotNull(history);
        var statusChange = history.Single(change => change.Kind == "status");

        Assert.AreEqual("Open", statusChange.OldValue);
        Assert.AreEqual("Investigating", statusChange.NewValue);
        Assert.AreEqual(_operator.UserId, statusChange.ActorUserId);
    }

    // ÚJ TESZT: tiltott állapotváltás hibát ad, és nem módosítja az incidens állapotát, revízióját vagy előzményeit.
    [TestMethod]
    public async Task TransitionAsync_DisallowedTransition_RejectsChange()
    {
        var incident = await CreateIncidentAsync();

        await Assert.ThrowsExactlyAsync<InvalidOperationException>(() =>
            _incidentService.TransitionAsync(
                incident.Id,
                IncidentStatus.Resolved,
                expectedRevision: 0,
                _operator.UserId,
                CancellationToken.None));

        var current = await _incidentService.GetByIdAsync(
            incident.Id,
            CancellationToken.None);

        Assert.IsNotNull(current);
        Assert.AreEqual(IncidentStatus.Open, current.Status);
        Assert.AreEqual(0, current.Revisions.Status);

        var history = await _incidentService.GetHistoryAsync(
            incident.Id,
            CancellationToken.None);

        Assert.IsNotNull(history);
        Assert.AreEqual(1, history.Count);
    }

    // ÚJ TESZT: az első módosítás után a korábbi státuszrevízióval érkező második kérés konfliktust kap, az első módosítás pedig megmarad.
    [TestMethod]
    public async Task TransitionAsync_StaleRevision_RejectsSecondClientChange()
    {
        var incident = await CreateIncidentAsync();

        var firstUpdate = await _incidentService.TransitionAsync(
            incident.Id,
            IncidentStatus.Investigating,
            expectedRevision: 0,
            _operator.UserId,
            CancellationToken.None);

        Assert.IsNotNull(firstUpdate);
        Assert.AreEqual(1, firstUpdate.Revisions.Status);

        var conflict = await Assert.ThrowsExactlyAsync<RevisionConflictException>(() =>
            _incidentService.TransitionAsync(
                incident.Id,
                IncidentStatus.InProgress,
                expectedRevision: 0,
                _operator.UserId,
                CancellationToken.None));

        Assert.AreEqual("status", conflict.Field);
        Assert.AreEqual(1, conflict.CurrentRevision);
        Assert.AreEqual("Investigating", conflict.CurrentValue);
        Assert.AreEqual(1, conflict.Current.Status);

        var current = await _incidentService.GetByIdAsync(
            incident.Id,
            CancellationToken.None);

        Assert.IsNotNull(current);
        Assert.AreEqual(IncidentStatus.Investigating, current.Status);
        Assert.AreEqual(1, current.Revisions.Status);
    }

    private async Task<IncidentResponse> CreateIncidentAsync()
    {
        var request = new CreateIncidentRequest("Database connection lost", "postgres-main refuses connections.", IncidentPriority.High);

        return await _incidentService.CreateAsync(request, _operator.UserId, CancellationToken.None);
    }


    private async Task<IncidentResponse> CreateIncidentAsync(
        string title,
        IncidentPriority priority = IncidentPriority.Medium,
        int? assigneeUserId = null,
        List<long>? eventIds = null)
    {
        var request = new CreateIncidentRequest(title, "Test incident.", priority, assigneeUserId, eventIds);

        return await _incidentService.CreateAsync(request, _operator.UserId, CancellationToken.None);
    }


    private Event AddEvent(int serviceId = 1)
    {
        var evt = new Event
        {
            SourceEventId = Guid.NewGuid().ToString(),
            ServiceId = serviceId,
            EventType = EventType.HighErrorRate,
            Severity = Severity.Error,
            OccurredAtUtc = DateTime.UtcNow,
            ReceivedAtUtc = DateTime.UtcNow,
        };
        _dbContext.Events.Add(evt);
        _dbContext.SaveChanges();

        return evt;
    }


    private User AddUser(string name, UserRole role, bool isActive = true)
    {
        var user = new User
        {
            Name = name,
            Email = $"{Guid.NewGuid()}@example.com",
            Role = role,
            IsActive = isActive,
            CreatedAtUtc = DateTime.UtcNow,
        };
        _dbContext.Users.Add(user);
        _dbContext.SaveChanges();

        return user;
    }
}
