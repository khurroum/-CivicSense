
namespace CivicSense.Facade.DTOs;

public sealed class CommunityPublicCommentDto
{
    public int Id { get; set; }

    public string Content { get; set; } = string.Empty;

    public DateTime CreatedAt { get; set; }
}

public sealed class CommunityEngagementDto
{
    public int IssueId { get; set; }

    public int ConfirmationCount { get; set; }

    public bool CurrentUserConfirmed { get; set; }

    public int PublicCommentCount { get; set; }

    public List<CommunityPublicCommentDto> Comments
    { get; set; } = new();
}
