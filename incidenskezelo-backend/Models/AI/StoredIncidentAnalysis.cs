namespace incidenskezelo_backend.Models.AI;

public sealed class StoredIncidentAnalysis
{
    public long AnalysisId { get; set; }

    public int IncidentId { get; set; }

    // A teljes IncidentAnalysisResult JSON-ként.
    public string ResultJson { get; set; } = string.Empty;

    public DateTime AnalyzedAtUtc { get; set; }

    public int? RequestedByUserId { get; set; }
}