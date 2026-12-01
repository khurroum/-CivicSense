
namespace CivicSense.Facade.DTOs;

public sealed class AiTriageStatusDto
{
    public bool Configured { get; set; }
}

public sealed class AiTriageGenerateRequest
{
    public byte[] RowVersion { get; set; }
        = Array.Empty<byte>();
}

public sealed class AiTriageHistoryDto
{
    public int Id { get; set; }
    public int IssueId { get; set; }

    public string Provider { get; set; } = "";
    public string ModelName { get; set; } = "";

    public int? SuggestedCategoryId { get; set; }
    public byte? SuggestedPriority { get; set; }

    public string? SuggestedSummary { get; set; }
    public string? Explanation { get; set; }

    public decimal? ConfidenceScore { get; set; }

    public bool IsReviewed { get; set; }
    public DateTime? ReviewedAt { get; set; }
    public DateTime CreatedAt { get; set; }
}
