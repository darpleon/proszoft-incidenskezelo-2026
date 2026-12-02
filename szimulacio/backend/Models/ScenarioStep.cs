using System.Text.Json;

namespace backend.Models;

public class ScenarioStep
{
    public int DelaySeconds { get; set; }

    public int? OccurredAtOffsetSeconds { get; set; }

    public int? RepeatOfStep { get; set; }

    public JsonElement? RawBody { get; set; }

    public string CorrelationKey { get; set; } = string.Empty;

    public string ServiceCode { get; set; } = string.Empty;

    public EventType EventType { get; set; }

    public Severity Severity { get; set; }

    public string? Summary { get; set; }

    public object? Payload { get; set; }
}
