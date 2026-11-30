namespace backend.Models;

public class ScenarioStep
{
    // Ha értéket kap, a runner ezt a nyers JSON-t küldi el.
    public string? RawJson { get; set; }

    // Ennyi másodpercet várjon ez előtt az esemény előtt.
    public int DelaySeconds { get; set; }

    // Az előző esemény újbóli publikálása.
    public bool RepeatPreviousEvent { get; set; }

    // Opcionálisan kézzel megadható időeltolás.
    public int? OccurredAtOffsetSeconds { get; set; }

    public DateTime? OccurredAtUtc { get; set; }

    public string CorrelationKey { get; set; } = string.Empty;

    public string ServiceCode { get; set; } = string.Empty;

    public EventType EventType { get; set; }

    public Severity Severity { get; set; }

    public string? Summary { get; set; }

    public object? Payload { get; set; }
}
