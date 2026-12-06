
using CivicSense.Entities;

namespace CivicSense.Facade.DTOs;

public sealed class CommunityIssueDto
{
    public int Id { get; set; }

    public string Title { get; set; } = string.Empty;

    public string Description { get; set; } = string.Empty;

    public string CategoryName { get; set; } = string.Empty;

    public byte Status { get; set; }

    public string StatusName =>
        IssueStatusLookup.NameOf(Status);

    public byte Priority { get; set; }

    public string PriorityName =>
        IssuePriorityLookup.NameOf(Priority);

    public DateTime CreatedAt { get; set; }
}

public sealed class CommunityFeedDto
{
    public List<CommunityIssueDto> Items { get; set; }
        = new();

    public string Search { get; set; } = string.Empty;

    public int? CategoryId { get; set; }

    public int Page { get; set; } = 1;

    public int PageSize { get; set; } = 12;

    public int TotalCount { get; set; }

    public int TotalPages =>
        Math.Max(
            1,
            (int)Math.Ceiling(
                TotalCount / (double)PageSize));
}
