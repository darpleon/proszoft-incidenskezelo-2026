using incidenskezelo_backend.Data;
using incidenskezelo_backend.Models;
using incidenskezelo_backend.Models.Incident;
using incidenskezelo_backend.Services;
using incidenskezelo_backend.Tests.Helpers;

namespace incidenskezelo_backend.Tests.Services;

[TestClass]
public class IncidentServiceConcurrencyTests
{
    private string _databaseName = null!;
    private AppDbContext _setupContext = null!;
    private AppDbContext _annaContext = null!;
    private AppDbContext _benceContext = null!;
    private BeforeFirstSaveInterceptor _beforeAnnaSaves = null!;
    private IncidentService _annaService = null!;
    private IncidentService _benceService = null!;
    private ManualTimeProvider _clock = null!;
    private User _anna = null!;
    private User _bence = null!;


    [TestInitialize]
    public void Setup()
    {
        _databaseName = Guid.NewGuid().ToString();
        _beforeAnnaSaves = new BeforeFirstSaveInterceptor();
        _setupContext = TestDbContextFactory.Create(_databaseName);
        _annaContext = TestDbContextFactory.Create(_databaseName, _beforeAnnaSaves);
        _benceContext = TestDbContextFactory.Create(_databaseName);
        _clock = new ManualTimeProvider();
        _annaService = new IncidentService(_annaContext, _clock);
        _benceService = new IncidentService(_benceContext, _clock);
        _anna = AddUser("Kovács Anna");
        _bence = AddUser("Tóth Bence");
    }


    [TestCleanup]
    public void Cleanup()
    {
        _setupContext.Dispose();
        _annaContext.Dispose();
        _benceContext.Dispose();
    }


    [TestMethod]
    public async Task UpdatePriorityAsync_SameFieldSavedMeanwhile_ThrowsRevisionConflict()
    {
        var incident = await CreateIncidentAsync();
        _beforeAnnaSaves.RunOnce(() =>
            _benceService.UpdatePriorityAsync(incident.Id, IncidentPriority.Critical, 0, _bence.UserId, CancellationToken.None));

        var conflict = await Assert.ThrowsExactlyAsync<RevisionConflictException>(() =>
            _annaService.UpdatePriorityAsync(incident.Id, IncidentPriority.Medium, 0, _anna.UserId, CancellationToken.None));

        Assert.AreEqual("priority", conflict.Field);
        Assert.AreEqual("Critical", conflict.CurrentValue);
        Assert.AreEqual(1, conflict.CurrentRevision);
    }


    [TestMethod]
    public async Task UpdatePriorityAsync_SameFieldSavedMeanwhile_KeepsOtherUsersValue()
    {
        var incident = await CreateIncidentAsync();
        _beforeAnnaSaves.RunOnce(() =>
            _benceService.UpdatePriorityAsync(incident.Id, IncidentPriority.Critical, 0, _bence.UserId, CancellationToken.None));

        await Assert.ThrowsExactlyAsync<RevisionConflictException>(() =>
            _annaService.UpdatePriorityAsync(incident.Id, IncidentPriority.Medium, 0, _anna.UserId, CancellationToken.None));

        var stored = await ReadFreshAsync(incident.Id);
        Assert.AreEqual(IncidentPriority.Critical, stored.Priority);
        Assert.AreEqual(1, stored.Revisions.Priority);
    }


    [TestMethod]
    public async Task UpdatePriorityAsync_OtherFieldSavedMeanwhile_SavesBothChanges()
    {
        var incident = await CreateIncidentAsync();
        _beforeAnnaSaves.RunOnce(() =>
            _benceService.UpdateAssigneeAsync(incident.Id, _bence.UserId, 0, _bence.UserId, CancellationToken.None));

        await _annaService.UpdatePriorityAsync(incident.Id, IncidentPriority.Medium, 0, _anna.UserId, CancellationToken.None);

        var stored = await ReadFreshAsync(incident.Id);
        Assert.AreEqual(IncidentPriority.Medium, stored.Priority);
        Assert.AreEqual(_bence.UserId, stored.AssigneeUserId);
        Assert.AreEqual(1, stored.Revisions.Priority);
        Assert.AreEqual(1, stored.Revisions.Assignee);
    }


    [TestMethod]
    public async Task UpdateAssigneeAsync_OtherFieldSavedMeanwhile_SavesBothChanges()
    {
        var incident = await CreateIncidentAsync();
        _beforeAnnaSaves.RunOnce(() =>
            _benceService.UpdateTitleAsync(incident.Id, "Database is down", 0, _bence.UserId, CancellationToken.None));

        await _annaService.UpdateAssigneeAsync(incident.Id, _anna.UserId, 0, _anna.UserId, CancellationToken.None);

        var stored = await ReadFreshAsync(incident.Id);
        Assert.AreEqual(_anna.UserId, stored.AssigneeUserId);
        Assert.AreEqual("Database is down", stored.Title);
    }


    [TestMethod]
    public async Task TransitionAsync_StaleRevision_ReturnsWhoChangedIt()
    {
        var incident = await CreateIncidentAsync();
        await _benceService.TransitionAsync(incident.Id, IncidentStatus.Investigating, 0, _bence.UserId, CancellationToken.None);

        var conflict = await Assert.ThrowsExactlyAsync<RevisionConflictException>(() =>
            _annaService.TransitionAsync(incident.Id, IncidentStatus.Declined, 0, _anna.UserId, CancellationToken.None));

        Assert.AreEqual("status", conflict.Field);
        Assert.AreEqual("Tóth Bence", conflict.ChangedBy);
        Assert.AreEqual(_clock.GetUtcNow().UtcDateTime, conflict.ChangedAtUtc);
    }


    [TestMethod]
    public async Task UpdateCommentBodyAsync_StaleRevision_ReturnsWhoChangedIt()
    {
        var incident = await CreateIncidentAsync();
        var comment = await _annaService.AddCommentAsync(incident.Id, "original wording", _anna.UserId, CancellationToken.None);
        await _annaService.UpdateCommentBodyAsync(incident.Id, comment.CommentIndex, "reworded", 0, _anna.UserId, CancellationToken.None);

        var conflict = await Assert.ThrowsExactlyAsync<CommentRevisionConflictException>(() =>
            _annaService.UpdateCommentBodyAsync(incident.Id, comment.CommentIndex, "stale edit", 0, _anna.UserId, CancellationToken.None));

        Assert.AreEqual("Kovács Anna", conflict.ChangedBy);
        Assert.AreEqual(_clock.GetUtcNow().UtcDateTime, conflict.ChangedAtUtc);
    }


    [TestMethod]
    public async Task CreateAsync_EventLinkedMeanwhile_ThrowsArgumentException()
    {
        var evt = AddEvent();
        _beforeAnnaSaves.RunOnce(() => _benceService.CreateAsync(IncidentRequest("Bence's incident", evt), _bence.UserId, CancellationToken.None));

        await Assert.ThrowsExactlyAsync<ArgumentException>(() =>
            _annaService.CreateAsync(IncidentRequest("Anna's incident", evt), _anna.UserId, CancellationToken.None));
    }


    [TestMethod]
    public async Task CreateAsync_EventLinkedMeanwhile_KeepsFirstLink()
    {
        var evt = AddEvent();
        IncidentResponse? bencesIncident = null;
        _beforeAnnaSaves.RunOnce(async () =>
            bencesIncident = await _benceService.CreateAsync(IncidentRequest("Bence's incident", evt), _bence.UserId, CancellationToken.None));

        await Assert.ThrowsExactlyAsync<ArgumentException>(() =>
            _annaService.CreateAsync(IncidentRequest("Anna's incident", evt), _anna.UserId, CancellationToken.None));

        using var freshContext = TestDbContextFactory.Create(_databaseName);
        var linkedTo = freshContext.Incidents
            .Where(incident => incident.Events.Any(e => e.EventId == evt.EventId))
            .Select(incident => incident.PublicId)
            .Single();
        Assert.AreEqual(bencesIncident!.Id, linkedTo);
    }


    [TestMethod]
    public async Task LinkEventsAsync_EventLinkedMeanwhile_ThrowsWithTheTakenEvent()
    {
        var evt = AddEvent();
        var annasIncident = await CreateIncidentAsync();
        IncidentResponse? bencesIncident = null;
        _beforeAnnaSaves.RunOnce(async () =>
            bencesIncident = await _benceService.CreateAsync(IncidentRequest("Bence's incident", evt), _bence.UserId, CancellationToken.None));

        var conflict = await Assert.ThrowsExactlyAsync<EventsAlreadyLinkedException>(() =>
            _annaService.LinkEventsAsync(annasIncident.Id, [evt.EventId], _anna.UserId, CancellationToken.None));

        var linked = conflict.Events.Single();
        Assert.AreEqual(evt.EventId, linked.EventId);
        Assert.AreEqual(bencesIncident!.Id, linked.IncidentId);
    }


    private static CreateIncidentRequest IncidentRequest(string title, Event evt)
    {
        return new CreateIncidentRequest(title, "Test incident.", IncidentPriority.High, EventIds: [evt.EventId]);
    }


    private Event AddEvent()
    {
        var evt = new Event
        {
            SourceEventId = Guid.NewGuid().ToString(),
            ServiceId = 1,
            EventType = EventType.HighErrorRate,
            Severity = Severity.Error,
            OccurredAtUtc = DateTime.UtcNow,
            ReceivedAtUtc = DateTime.UtcNow,
        };
        _setupContext.Events.Add(evt);
        _setupContext.SaveChanges();

        return evt;
    }


    private async Task<IncidentResponse> CreateIncidentAsync()
    {
        var request = new CreateIncidentRequest("Database connection lost", "postgres-main refuses connections.", IncidentPriority.High);

        return await new IncidentService(_setupContext, _clock).CreateAsync(request, _anna.UserId, CancellationToken.None);
    }


    private async Task<IncidentResponse> ReadFreshAsync(Guid id)
    {
        using var freshContext = TestDbContextFactory.Create(_databaseName);
        var stored = await new IncidentService(freshContext, _clock).GetByIdAsync(id, CancellationToken.None);

        return stored!;
    }


    private User AddUser(string name)
    {
        var user = new User
        {
            Name = name,
            Email = $"{Guid.NewGuid()}@example.com",
            Role = UserRole.Operator,
            IsActive = true,
            CreatedAtUtc = DateTime.UtcNow,
        };
        _setupContext.Users.Add(user);
        _setupContext.SaveChanges();

        return user;
    }
}
