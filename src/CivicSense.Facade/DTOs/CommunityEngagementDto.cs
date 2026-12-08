
using System;
using System.Collections.Generic;

namespace CivicSense.Facade.DTOs;

public sealed class CommunityPublicCommentDto
{
    public int Id { get; set; }
    public int? ParentCommentId { get; set; }

    public string Content { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; }
    public DateTime? UpdatedAt { get; set; }

    public bool IsDeleted { get; set; }
    public bool IsMine { get; set; }
}

public sealed class CommunityEngagementDto
{
    public int IssueId { get; set; }

    public int ConfirmationCount { get; set; }
    public bool CurrentUserConfirmed { get; set; }

    public int PublicCommentCount { get; set; }

    public int CommentPage { get; set; } = 1;
    public int CommentTotalPages { get; set; } = 1;
    public int TopLevelCommentCount { get; set; }

    public List<CommunityPublicCommentDto> Comments
    { get; set; } = new();
}
