namespace incidenskezelo_backend.Contracts;

public sealed record HealthResponse(
    string Status,
    string Database,
    string RabbitMq,
    string Simulator,
    DateTime? LastEventReceivedAtUtc);
