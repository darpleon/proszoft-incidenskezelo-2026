using incidenskezelo_backend.Contracts;
using incidenskezelo_backend.Data;
using incidenskezelo_backend.Models;
using incidenskezelo_backend.Models.Incident;
using incidenskezelo_backend.Models.Incident.Changes;
using incidenskezelo_backend.Services;
using incidenskezelo_backend.Tests.Helpers;
using Microsoft.Extensions.Logging.Abstractions;
using System.Text.Json;

namespace incidenskezelo_backend.Tests.Services;

[TestClass]
public class EventServiceTests
{
    private AppDbContext _dbContext = null!;
    private EventService _eventService = null!;


    [TestInitialize]
    public void Setup()
    {
        _dbContext = TestDbContextFactory.Create();
        _eventService = TestEventServiceFactory.Create(_dbContext);
    }


    [TestCleanup]
    public void Cleanup()
    {
        _dbContext.Dispose();
    }


    [TestMethod]
    public async Task IngestAsync_ValidEvent_StoresEvent()
    {
        var request = CreateRequest(serviceCode: "orders-api");

        var result = await _eventService.IngestAsync(request, CancellationToken.None);

        Assert.AreEqual(EventIngestStatus.Created, result.Status);
        Assert.AreEqual(1, _dbContext.Events.Count());

        var stored = _dbContext.Events.Single();
        Assert.AreEqual(64, stored.SourceEventId.Length);
        Assert.AreEqual(EventType.HighLatency, stored.EventType);
        Assert.AreEqual(Severity.Warning, stored.Severity);
        Assert.AreNotEqual(default, stored.ReceivedAtUtc);


        Assert.AreEqual(1, _dbContext.Incidents.Count());

        var incident = _dbContext.Incidents.Single();

        Assert.AreEqual(IncidentStatus.Open, incident.Status);
        Assert.AreEqual(IncidentPriority.Medium, incident.Priority);
        Assert.AreEqual(incident.IncidentId, stored.IncidentId);
        Assert.AreEqual(incident.PublicId, result.Event!.IncidentId);
    }


    [TestMethod]
    public async Task IngestAsync_MatchingCorrelationKeyAcrossServices_AttachesToExistingIncident()
    {
        var first = await _eventService.IngestAsync(
            CreateRequest(
                serviceCode: "orders-api",
                eventType: "HighLatency",
                severity: "Warning",
                correlationKey: "PaymentFlow-42"),
            CancellationToken.None);

        var second = await _eventService.IngestAsync(
            CreateRequest(
                serviceCode: "postgres-main",
                eventType: "DbConnectionError",
                severity: "Critical",
                summary: "Database connection failure",
                correlationKey: " paymentflow-42 "),
            CancellationToken.None);

        Assert.AreEqual(EventIngestStatus.Created, first.Status);
        Assert.AreEqual(EventIngestStatus.Created, second.Status);

        Assert.AreEqual(2, _dbContext.Events.Count());
        Assert.AreEqual(1, _dbContext.Incidents.Count());

        Assert.AreEqual(first.Event!.IncidentId, second.Event!.IncidentId);

        var incident = _dbContext.Incidents.Single();
        Assert.AreEqual(IncidentPriority.Critical, incident.Priority);

        var firstStoredEvent = _dbContext.Events.Single(evt => evt.EventType == EventType.HighLatency);
        var secondStoredEvent = _dbContext.Events.Single(evt => evt.EventType == EventType.DbConnectionError);

        Assert.AreEqual(incident.IncidentId, firstStoredEvent.IncidentId);
        Assert.AreEqual(incident.IncidentId, secondStoredEvent.IncidentId);
    }

    [TestMethod]
    public async Task IngestAsync_DifferentCorrelationKey_DoesNotFallbackToServiceAndFamily()
    {
        var first = await _eventService.IngestAsync(
            CreateRequest(
                eventType: "HighLatency",
                correlationKey: "checkout-flow-A"),
            CancellationToken.None);

        var second = await _eventService.IngestAsync(
            CreateRequest(
                eventType: "HighErrorRate",
                severity: "Error",
                summary: "A separate checkout flow has an increased error rate",
                correlationKey: "checkout-flow-B"),
            CancellationToken.None);

        Assert.AreEqual(EventIngestStatus.Created, first.Status);
        Assert.AreEqual(EventIngestStatus.Created, second.Status);

        Assert.AreEqual(2, _dbContext.Events.Count());
        Assert.AreEqual(2, _dbContext.Incidents.Count());

        Assert.AreNotEqual(first.Event!.IncidentId, second.Event!.IncidentId);
    }

    [TestMethod]
    public async Task IngestAsync_CorrelationKeyMatchesMultipleIncidents_LeavesEventUnassigned()
    {
        var serviceId = _dbContext.Services
            .Single(service => service.Code == "orders-api")
            .ServiceId;

        var firstExistingEvent = CreateExistingEvent(serviceId, "Ambiguous-Flow", "Existing event 1");
        var secondExistingEvent = CreateExistingEvent(serviceId, "Ambiguous-Flow", "Existing event 2");

        _dbContext.Events.AddRange(firstExistingEvent, secondExistingEvent);
        await _dbContext.SaveChangesAsync();

        var context = new ChangeContext(DateTime.UtcNow, null);

        var firstIncident = Incident.Create(
            "First incident",
            "First incident description",
            IncidentPriority.Medium,
            context);
        firstIncident.Events.Add(firstExistingEvent);

        var secondIncident = Incident.Create(
            "Second incident",
            "Second incident description",
            IncidentPriority.Medium,
            context);
        secondIncident.Events.Add(secondExistingEvent);

        _dbContext.Incidents.AddRange(firstIncident, secondIncident);
        await _dbContext.SaveChangesAsync();

        var result = await _eventService.IngestAsync(
            CreateRequest(
                eventType: "ServiceDown",
                severity: "Critical",
                summary: "Incoming event matches both incidents",
                correlationKey: " ambiguous-flow "),
            CancellationToken.None);

        Assert.AreEqual(EventIngestStatus.Created, result.Status);
        Assert.IsNull(result.Event!.IncidentId);

        Assert.AreEqual(3, _dbContext.Events.Count());
        Assert.AreEqual(2, _dbContext.Incidents.Count());
    }

    [TestMethod]
    public async Task IngestAsync_MatchingNormalizedDependency_AttachesAcrossServices()
    {
        var first = await _eventService.IngestAsync(
            CreateRequest(
                serviceCode: "postgres-main",
                eventType: "DbConnectionError",
                severity: "Critical",
                summary: "Database connection failed",
                payload: CreatePayload("""{"dependency":"mssql"}""")),
            CancellationToken.None);

        var second = await _eventService.IngestAsync(
            CreateRequest(
                serviceCode: "web-portal",
                eventType: "HighErrorRate",
                severity: "Error",
                summary: "Errors caused by the database",
                payload: CreatePayload("""{"suspectedDependency":"database"}""")),
            CancellationToken.None);

        Assert.AreEqual(EventIngestStatus.Created, first.Status);
        Assert.AreEqual(EventIngestStatus.Created, second.Status);

        Assert.AreEqual(2, _dbContext.Events.Count());
        Assert.AreEqual(1, _dbContext.Incidents.Count());
        Assert.AreEqual(first.Event!.IncidentId, second.Event!.IncidentId);

        var incident = _dbContext.Incidents.Single();

        Assert.AreEqual(
            incident.IncidentId,
            _dbContext.Events.Single(evt => evt.EventType == EventType.DbConnectionError).IncidentId);
        Assert.AreEqual(
            incident.IncidentId,
            _dbContext.Events.Single(evt => evt.EventType == EventType.HighErrorRate).IncidentId);
    }

    [TestMethod]
    public async Task IngestAsync_PayloadHasScenarioDescription_AddsItToIncidentDescription()
    {
        await _eventService.IngestAsync(
            CreateRequest(payload: CreatePayload("""{"scenarioDescription":"Spec 22.3: orders-api slows down step by step."}""")),
            CancellationToken.None);

        var incident = _dbContext.Incidents.Single();

        StringAssert.StartsWith(
            incident.Description,
            "Automatically created from an incoming event.\n\nSpec 22.3: orders-api slows down step by step.\n\nAffected service:");
    }


    [TestMethod]
    public async Task IngestAsync_PayloadWithoutScenarioDescription_KeepsDefaultIncidentDescription()
    {
        await _eventService.IngestAsync(
            CreateRequest(payload: CreatePayload("""{"responseTimeMs":300}""")),
            CancellationToken.None);

        var incident = _dbContext.Incidents.Single();

        StringAssert.StartsWith(
            incident.Description,
            "Automatically created from an incoming event.\n\nAffected service:");
    }


    [TestMethod]
    public async Task IngestAsync_SameServiceAndIncidentFamily_AttachesToExistingIncident()
    {
        var first = await _eventService.IngestAsync(
            CreateRequest(
                serviceCode: "orders-api",
                eventType: "HighLatency",
                severity: "Warning",
                summary: "Response time is increasing"),
            CancellationToken.None);

        var second = await _eventService.IngestAsync(
            CreateRequest(
                serviceCode: "orders-api",
                eventType: "HighErrorRate",
                severity: "Warning",
                summary: "Error rate is increasing"),
            CancellationToken.None);

        Assert.AreEqual(EventIngestStatus.Created, first.Status);
        Assert.AreEqual(EventIngestStatus.Created, second.Status);

        Assert.AreEqual(2, _dbContext.Events.Count());
        Assert.AreEqual(1, _dbContext.Incidents.Count());
        Assert.AreEqual(first.Event!.IncidentId, second.Event!.IncidentId);

        var incident = _dbContext.Incidents.Single();

        Assert.AreEqual(IncidentPriority.Medium, incident.Priority);
        Assert.AreEqual(
            incident.IncidentId,
            _dbContext.Events.Single(evt => evt.EventType == EventType.HighLatency).IncidentId);
        Assert.AreEqual(
            incident.IncidentId,
            _dbContext.Events.Single(evt => evt.EventType == EventType.HighErrorRate).IncidentId);
    }

    [TestMethod]
    public async Task IngestAsync_ServiceRecoveredWithoutCandidate_DoesNotCreateIncident()
    {
        var result = await _eventService.IngestAsync(
            CreateRequest(
                serviceCode: "payment-gw",
                eventType: "ServiceRecovered",
                severity: "Info",
                summary: "The payment service has recovered"),
            CancellationToken.None);

        Assert.AreEqual(EventIngestStatus.Created, result.Status);
        Assert.IsNull(result.Event!.IncidentId);

        Assert.AreEqual(1, _dbContext.Events.Count());
        Assert.AreEqual(0, _dbContext.Incidents.Count());
    }

    [TestMethod]
    public async Task IngestAsync_ServiceRecoveredWithMatchingKey_AttachesWithoutResolvingIncident()
    {
        var trigger = await _eventService.IngestAsync(
            CreateRequest(
                serviceCode: "payment-gw",
                eventType: "ServiceDown",
                severity: "Critical",
                summary: "Payment service is unavailable",
                correlationKey: "payment-recovery-flow"),
            CancellationToken.None);

        var recovery = await _eventService.IngestAsync(
            CreateRequest(
                serviceCode: "payment-gw",
                eventType: "ServiceRecovered",
                severity: "Info",
                summary: "Payment service has recovered",
                correlationKey: "payment-recovery-flow"),
            CancellationToken.None);

        Assert.AreEqual(EventIngestStatus.Created, trigger.Status);
        Assert.AreEqual(EventIngestStatus.Created, recovery.Status);
        Assert.AreEqual(trigger.Event!.IncidentId, recovery.Event!.IncidentId);

        var incident = _dbContext.Incidents.Single();

        Assert.AreEqual(IncidentStatus.Open, incident.Status);
        Assert.AreEqual(IncidentPriority.Critical, incident.Priority);
        Assert.AreEqual(2, _dbContext.Events.Count());
        Assert.AreEqual(1, _dbContext.Incidents.Count());
    }

    [TestMethod]
    [DataRow("Info", "Low")]
    [DataRow("Warning", "Medium")]
    [DataRow("Error", "High")]
    [DataRow("Critical", "Critical")]
    public async Task IngestAsync_TriggerSeverity_SetsIncidentPriority(
    string severity,
    string expectedPriority)
    {
        var result = await _eventService.IngestAsync(
            CreateRequest(
                eventType: "HighLatency",
                severity: severity),
            CancellationToken.None);

        Assert.AreEqual(EventIngestStatus.Created, result.Status);
        Assert.AreEqual(1, _dbContext.Incidents.Count());

        var incident = _dbContext.Incidents.Single();

        Assert.AreEqual(expectedPriority, incident.Priority.ToString());
        Assert.AreEqual(incident.PublicId, result.Event!.IncidentId);
    }

    [TestMethod]
    [DataRow("Resolved")]
    [DataRow("Declined")]
    public async Task IngestAsync_MatchingKeyOnClosedIncident_CreatesNewIncident(
    string closedStatusName)
    {
        const string correlationKey = "closed-incident-flow";

        var first = await _eventService.IngestAsync(
            CreateRequest(
                eventType: "ServiceDown",
                severity: "Error",
                summary: "Initial outage",
                correlationKey: correlationKey),
            CancellationToken.None);

        Assert.AreEqual(EventIngestStatus.Created, first.Status);

        var oldIncident = _dbContext.Incidents.Single();
        var context = new ChangeContext(DateTime.UtcNow, null);
        var closedStatus = Enum.Parse<IncidentStatus>(closedStatusName);

        if (closedStatus == IncidentStatus.Declined)
        {
            oldIncident.TransitionTo(IncidentStatus.Declined, context);
        }
        else
        {
            oldIncident.TransitionTo(IncidentStatus.Investigating, context);
            oldIncident.TransitionTo(IncidentStatus.InProgress, context);
            oldIncident.TransitionTo(IncidentStatus.Verifying, context);
            oldIncident.TransitionTo(IncidentStatus.Resolved, context);
        }

        await _dbContext.SaveChangesAsync();

        var second = await _eventService.IngestAsync(
            CreateRequest(
                eventType: "ServiceDown",
                severity: "Critical",
                summary: "A later outage event",
                correlationKey: correlationKey),
            CancellationToken.None);

        Assert.AreEqual(EventIngestStatus.Created, second.Status);
        Assert.AreEqual(2, _dbContext.Incidents.Count());

        var newIncident = _dbContext.Incidents
            .Single(incident => incident.IncidentId != oldIncident.IncidentId);

        Assert.AreEqual(closedStatus, oldIncident.Status);
        Assert.AreEqual(IncidentStatus.Open, newIncident.Status);
        Assert.AreNotEqual(oldIncident.PublicId, second.Event!.IncidentId);
        Assert.AreEqual(newIncident.PublicId, second.Event.IncidentId);
    }

    [TestMethod]
    public async Task IngestAsync_OutOfOrderEvent_AttachesAndListsByOccurrenceTime()
    {
        const string correlationKey = "out-of-order-flow";

        var laterOccurredAt =
            new DateTime(2026, 10, 14, 12, 5, 0, DateTimeKind.Utc);
        var earlierOccurredAt =
            new DateTime(2026, 10, 14, 12, 2, 0, DateTimeKind.Utc);

        var firstReceived = await _eventService.IngestAsync(
            CreateRequest(
                eventType: "HighLatency",
                summary: "Event that occurred later",
                correlationKey: correlationKey,
                occurredAtUtc: laterOccurredAt),
            CancellationToken.None);

        var secondReceived = await _eventService.IngestAsync(
            CreateRequest(
                eventType: "HighErrorRate",
                summary: "Event that occurred earlier but arrived later",
                correlationKey: correlationKey,
                occurredAtUtc: earlierOccurredAt),
            CancellationToken.None);

        Assert.AreEqual(EventIngestStatus.Created, firstReceived.Status);
        Assert.AreEqual(EventIngestStatus.Created, secondReceived.Status);
        Assert.AreEqual(firstReceived.Event!.IncidentId, secondReceived.Event!.IncidentId);
        Assert.AreEqual(1, _dbContext.Incidents.Count());

        var incidentEvents = await _eventService.GetByIncidentAsync(
            firstReceived.Event.IncidentId!.Value,
            CancellationToken.None);

        Assert.IsNotNull(incidentEvents);
        Assert.AreEqual(2, incidentEvents.Count);
        Assert.AreEqual(
            "Event that occurred earlier but arrived later",
            incidentEvents[0].Summary);
        Assert.AreEqual(
            "Event that occurred later",
            incidentEvents[1].Summary);
    }


    [TestMethod]
    public async Task IngestAsync_SameContentTwice_StoresOnlyOneEvent()
    {
        var first = await _eventService.IngestAsync(CreateRequest(), CancellationToken.None);

        var second = await _eventService.IngestAsync(CreateRequest(), CancellationToken.None);

        Assert.AreEqual(EventIngestStatus.Created, first.Status);
        Assert.AreEqual(EventIngestStatus.AlreadyReceived, second.Status);
        Assert.AreEqual(first.Event!.EventId, second.Event!.EventId);
        Assert.AreEqual(1, _dbContext.Events.Count());
    }


    [TestMethod]
    public async Task IngestAsync_UnknownServiceCode_ReturnsInvalid()
    {
        var request = CreateRequest(serviceCode: "unknown-service");

        var result = await _eventService.IngestAsync(request, CancellationToken.None);

        Assert.AreEqual(EventIngestStatus.Invalid, result.Status);
        Assert.AreEqual("Unknown service code 'unknown-service'.", result.Error);
        Assert.AreEqual(0, _dbContext.Events.Count());
    }


    [TestMethod]
    [DataRow("Timeout", "Warning", DisplayName = "unknown event type")]
    [DataRow("HighLatency", "Urgent", DisplayName = "unknown severity")]
    [DataRow("HighLatency", "3", DisplayName = "severity as a number")]
    public async Task IngestAsync_UnknownEventTypeOrSeverity_ReturnsInvalid(string eventType, string severity)
    {
        var request = CreateRequest(eventType: eventType, severity: severity);

        var result = await _eventService.IngestAsync(request, CancellationToken.None);

        Assert.AreEqual(EventIngestStatus.Invalid, result.Status);
        Assert.AreEqual(0, _dbContext.Events.Count());
    }


    [TestMethod]
    public async Task GetByIncidentAsync_LinkedEvents_ReturnsOnlyThoseEvents()
    {
        await _eventService.IngestAsync(
            CreateRequest(eventType: "ServiceRecovered", severity: "Info", summary: "linked"),
            CancellationToken.None);

        await _eventService.IngestAsync(
            CreateRequest(eventType: "ServiceRecovered", severity: "Info", summary: "other"),
            CancellationToken.None);

        var incident = Incident.Create(
            "Orders API errors",
            "POST /orders returns 500.",
            IncidentPriority.High,
            new ChangeContext(DateTime.UtcNow, null));

        incident.LinkEvents(
            [_dbContext.Events.Single(evt => evt.Summary == "linked")],
            new ChangeContext(DateTime.UtcNow, null));

        _dbContext.Incidents.Add(incident);
        await _dbContext.SaveChangesAsync();

        var events = await _eventService.GetByIncidentAsync(
            incident.PublicId,
            CancellationToken.None);

        Assert.IsNotNull(events);
        Assert.AreEqual(1, events.Count);
        Assert.AreEqual("linked", events[0].Summary);
        Assert.AreEqual(incident.PublicId, events[0].IncidentId);
    }


    [TestMethod]
    public async Task GetLatestAsync_UnlinkedOnly_SkipsNewerLinkedEvents()
    {
        await _eventService.IngestAsync(
            CreateRequest(eventType: "ServiceRecovered", severity: "Info", summary: "unlinked"),
            CancellationToken.None);

        await _eventService.IngestAsync(
            CreateRequest(eventType: "ServiceRecovered", severity: "Info", summary: "linked"),
            CancellationToken.None);
        var incident = Incident.Create("Orders API errors", "POST /orders returns 500.", IncidentPriority.High, new ChangeContext(DateTime.UtcNow, null));
        incident.Events.Add(_dbContext.Events.Single(evt => evt.Summary == "linked"));
        _dbContext.Incidents.Add(incident);
        await _dbContext.SaveChangesAsync();

        var events = await _eventService.GetLatestAsync(1, true, CancellationToken.None);

        Assert.AreEqual(1, events.Count);
        Assert.AreEqual("unlinked", events[0].Summary);
    }


    [TestMethod]
    public async Task GetByIncidentAsync_UnknownIncident_ReturnsNull()
    {
        var events = await _eventService.GetByIncidentAsync(Guid.NewGuid(), CancellationToken.None);

        Assert.IsNull(events);
    }


    [TestMethod]
    public async Task GetByIdAsync_UnknownId_ReturnsNull()
    {
        var result = await _eventService.GetByIdAsync(999, CancellationToken.None);

        Assert.IsNull(result);
    }


    private static CreateEventRequest CreateRequest(
        string serviceCode = "orders-api",
        string eventType = "HighLatency",
        string severity = "Warning",
        string summary = "Response time above threshold",
        string? correlationKey = null,
        JsonElement? payload = null,
        DateTime? occurredAtUtc = null)
    {
        return new CreateEventRequest
        {
            ServiceCode = serviceCode,
            EventType = eventType,
            Severity = severity,
            OccurredAtUtc = occurredAtUtc
                ?? new DateTime(2026, 10, 14, 12, 0, 0, DateTimeKind.Utc),
            Summary = summary,
            CorrelationKey = correlationKey,
            Payload = payload,

        };
    }

    private static JsonElement CreatePayload(string json)
    {
        using var document = JsonDocument.Parse(json);
        return document.RootElement.Clone();
    }

    private static Event CreateExistingEvent(
    int serviceId,
    string correlationKey,
    string summary)
    {
        return new Event
        {
            SourceEventId = Guid.NewGuid().ToString("N").PadRight(64, '0'),
            ServiceId = serviceId,
            EventType = EventType.HighLatency,
            Severity = Severity.Warning,
            OccurredAtUtc = DateTime.UtcNow,
            ReceivedAtUtc = DateTime.UtcNow,
            CorrelationKey = correlationKey,
            Summary = summary,
        };
    }
}
