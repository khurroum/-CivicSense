
using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using CivicSense.DataAccess;
using CivicSense.Entities;
using CivicSense.Facade.DTOs;
using CivicSense.Facade.Interface;
using Microsoft.EntityFrameworkCore;

namespace CivicSense.Facade.Implementation;

public sealed class CommunityEngagementService
    : ICommunityEngagementService
{
    private const int PageSize = 10;
    private const int MaxCommentLength = 2000;

    private readonly ApplicationDbContext _db;
    private readonly IIssueConfirmationService _confirmations;

    public CommunityEngagementService(
        ApplicationDbContext db,
        IIssueConfirmationService confirmations)
    {
        _db = db;
        _confirmations = confirmations;
    }

    private async Task RequireActiveAsync(
        int actorId, CancellationToken ct)
    {
        bool active = await _db.Users.AsNoTracking()
            .AnyAsync(x =>
                x.Id == actorId && x.IsActive, ct);

        if (!active)
            throw new UnauthorizedAccessException(
                "Your account is not active.");
    }

    private async Task RequireResidentAsync(
        int actorId, CancellationToken ct)
    {
        bool allowed = await _db.Users.AsNoTracking()
            .AnyAsync(x =>
                x.Id == actorId &&
                x.IsActive &&
                x.Role == UserRoleLookup.Resident, ct);

        if (!allowed)
            throw new UnauthorizedAccessException(
                "Only Residents can participate.");
    }

    private async Task<Issue?> PublishedIssueAsync(
        int issueId, CancellationToken ct)
    {
        if (issueId <= 0)
            return null;

        var issue = await _db.Issues.AsNoTracking()
            .SingleOrDefaultAsync(x => x.Id == issueId, ct);

        return issue != null && IssueAccess.IsPublished(issue)
            ? issue
            : null;
    }

    private async Task<Issue> RequirePublishedAsync(
        int issueId, CancellationToken ct)
    {
        return await PublishedIssueAsync(issueId, ct)
            ?? throw new KeyNotFoundException(
                "This community report is unavailable.");
    }

    private static string ValidateContent(string? content)
    {
        string result = content?.Trim() ?? "";

        if (result.Length == 0)
            throw new ValidationException(
                "Please write a comment.");

        if (result.Length > MaxCommentLength)
            throw new ValidationException(
                "Comments cannot exceed 2000 characters.");

        return result;
    }

    private async Task NotifyAsync(
        int recipientId,
        int actorId,
        int issueId,
        int commentId,
        string title,
        string message,
        string type,
        CancellationToken ct)
    {
        if (recipientId <= 0 || recipientId == actorId)
            return;

        bool active = await _db.Users.AsNoTracking()
            .AnyAsync(x => x.Id == recipientId && x.IsActive, ct);

        if (!active)
            return;

        _db.Notifications.Add(new Notification
        {
            UserId = recipientId,
            IssueId = issueId,
            CommentId = commentId,
            Title = title,
            Message = message,
            NotificationType = type,
            CreatedAt = DateTime.UtcNow,
            IsRead = false
        });
    }

    public Task<CommunityEngagementDto?> GetAsync(
        int issueId,
        int actorId,
        CancellationToken cancellationToken = default)
    {
        return GetPageAsync(
            issueId, actorId, 1, null, cancellationToken);
    }

    public async Task<CommunityEngagementDto?> GetPageAsync(
        int issueId,
        int actorId,
        int page,
        int? focusCommentId = null,
        CancellationToken cancellationToken = default)
    {
        var ct = cancellationToken;

        await RequireActiveAsync(actorId, ct);

        if (await PublishedIssueAsync(issueId, ct) == null)
            return null;

        int confirmations = await _db.IssueConfirmations
            .AsNoTracking()
            .CountAsync(x =>
                x.IssueId == issueId && x.IsConfirmed, ct);

        bool mine = await _db.IssueConfirmations
            .AsNoTracking()
            .AnyAsync(x =>
                x.IssueId == issueId &&
                x.UserId == actorId &&
                x.IsConfirmed, ct);

        // Internal comments never appear in the community.
        var query = _db.IssueComments.AsNoTracking()
            .Where(x =>
                x.IssueId == issueId && !x.IsInternal);

        int visibleCount = await query
            .CountAsync(x => !x.IsDeleted, ct);

        // Include deleted roots as conversation placeholders
        // if their replies still exist.
        var roots = query
            .Where(x =>
                x.ParentCommentId == null &&
                (!x.IsDeleted ||
                 query.Any(reply =>
                     reply.ParentCommentId == x.Id &&
                     !reply.IsDeleted)));

        int rootCount = await roots.CountAsync(ct);

        int pages = Math.Max(
            1, (int)Math.Ceiling(rootCount / (double)PageSize));

        int current = Math.Clamp(page, 1, pages);

        if (focusCommentId is > 0)
        {
            var target = await query
                .Where(x => x.Id == focusCommentId)
                .Select(x => new
                {
                    x.Id,
                    x.ParentCommentId
                })
                .SingleOrDefaultAsync(ct);

            if (target != null)
            {
                int rootId = target.ParentCommentId
                    ?? target.Id;

                var focusRoot = await roots
                    .Where(x => x.Id == rootId)
                    .Select(x => new
                    {
                        x.Id,
                        x.CreatedAt
                    })
                    .SingleOrDefaultAsync(ct);

                if (focusRoot != null)
                {
                    int newer = await roots.CountAsync(x =>
                        x.CreatedAt > focusRoot.CreatedAt ||
                        (x.CreatedAt == focusRoot.CreatedAt &&
                         x.Id > focusRoot.Id), ct);

                    current = newer / PageSize + 1;
                }
            }
        }

        var selectedIds = await roots
            .OrderByDescending(x => x.CreatedAt)
            .ThenByDescending(x => x.Id)
            .Skip((current - 1) * PageSize)
            .Take(PageSize)
            .Select(x => x.Id)
            .ToListAsync(ct);

        var comments = await query
            .Where(x =>
                selectedIds.Contains(x.Id) ||
                (x.ParentCommentId.HasValue &&
                 selectedIds.Contains(x.ParentCommentId.Value) &&
                 !x.IsDeleted))
            .OrderBy(x => x.CreatedAt)
            .ThenBy(x => x.Id)
            .Select(x => new CommunityPublicCommentDto
            {
                Id = x.Id,
                ParentCommentId = x.ParentCommentId,
                Content = x.IsDeleted ? "" : x.Content,
                IsDeleted = x.IsDeleted,
                IsMine = x.UserId == actorId,
                CreatedAt = x.CreatedAt,
                UpdatedAt = x.UpdatedAt
            })
            .ToListAsync(ct);

        return new CommunityEngagementDto
        {
            IssueId = issueId,
            ConfirmationCount = confirmations,
            CurrentUserConfirmed = mine,
            PublicCommentCount = visibleCount,
            CommentPage = current,
            CommentTotalPages = pages,
            TopLevelCommentCount = rootCount,
            Comments = comments
        };
    }

    public async Task SetConfirmationAsync(
        int issueId,
        int actorId,
        bool confirmed,
        CancellationToken cancellationToken = default)
    {
        await RequireResidentAsync(
            actorId, cancellationToken);

        await RequirePublishedAsync(
            issueId, cancellationToken);

        await _confirmations.ConfirmAsync(
            issueId, actorId, confirmed);
    }

    public async Task AddPublicCommentAsync(
        int issueId,
        int actorId,
        string? content,
        CancellationToken cancellationToken = default)
    {
        var ct = cancellationToken;

        await RequireResidentAsync(actorId, ct);

        var issue = await RequirePublishedAsync(issueId, ct);
        string text = ValidateContent(content);

        var comment = new IssueComment
        {
            IssueId = issueId,
            UserId = actorId,
            Content = text,
            ParentCommentId = null,
            IsInternal = false,
            IsDeleted = false,
            CreatedAt = DateTime.UtcNow
        };

        // Allocate the comment ID before creating its
        // linked notification, within one transaction.
        await using var transaction =
            await _db.Database.BeginTransactionAsync(ct);

        _db.IssueComments.Add(comment);
        await _db.SaveChangesAsync(ct);

        await NotifyAsync(
            issue.ReporterId,
            actorId,
            issueId,
            comment.Id,
            "New comment on your report",
            "Someone commented on your civic report.",
            "CommunityComment",
            ct);

        await _db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
    }

    public async Task AddReplyAsync(
        int issueId,
        int actorId,
        int parentCommentId,
        string? content,
        CancellationToken cancellationToken = default)
    {
        var ct = cancellationToken;

        await RequireResidentAsync(actorId, ct);
        await RequirePublishedAsync(issueId, ct);

        if (parentCommentId <= 0)
            throw new ValidationException(
                "Select a valid comment.");

        string text = ValidateContent(content);

        var parent = await _db.IssueComments.AsNoTracking()
            .SingleOrDefaultAsync(x =>
                x.Id == parentCommentId &&
                x.IssueId == issueId &&
                !x.IsDeleted &&
                !x.IsInternal, ct);

        if (parent == null)
            throw new ValidationException(
                "The comment is no longer available.");

        int rootId = parent.ParentCommentId ?? parent.Id;

        var root = await _db.IssueComments.AsNoTracking()
            .SingleOrDefaultAsync(x =>
                x.Id == rootId &&
                x.IssueId == issueId &&
                !x.IsDeleted &&
                !x.IsInternal &&
                x.ParentCommentId == null, ct);

        if (root == null)
            throw new ValidationException(
                "The discussion is unavailable.");

        var reply = new IssueComment
        {
            IssueId = issueId,
            UserId = actorId,
            ParentCommentId = rootId,
            Content = text,
            IsInternal = false,
            IsDeleted = false,
            CreatedAt = DateTime.UtcNow
        };

        await using var transaction =
            await _db.Database.BeginTransactionAsync(ct);

        _db.IssueComments.Add(reply);
        await _db.SaveChangesAsync(ct);

        // Notify the comment being replied to, not
        // always the root author.
        await NotifyAsync(
            parent.UserId,
            actorId,
            issueId,
            reply.Id,
            "New reply to your comment",
            "Someone replied to your community discussion.",
            "CommunityReply",
            ct);

        await _db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
    }

    public async Task EditCommentAsync(
        int issueId,
        int actorId,
        int commentId,
        string? content,
        CancellationToken cancellationToken = default)
    {
        var ct = cancellationToken;

        await RequireResidentAsync(actorId, ct);
        await RequirePublishedAsync(issueId, ct);

        string text = ValidateContent(content);

        var comment = await _db.IssueComments
            .SingleOrDefaultAsync(x =>
                x.Id == commentId &&
                x.IssueId == issueId &&
                !x.IsInternal &&
                !x.IsDeleted, ct);

        if (comment == null)
            throw new KeyNotFoundException(
                "Comment not found.");

        if (comment.UserId != actorId)
            throw new UnauthorizedAccessException(
                "You may edit only your own comments.");

        comment.Content = text;
        comment.UpdatedAt = DateTime.UtcNow;

        await _db.SaveChangesAsync(ct);
    }

    public async Task DeleteCommentAsync(
        int issueId,
        int actorId,
        int commentId,
        CancellationToken cancellationToken = default)
    {
        var ct = cancellationToken;

        await RequireResidentAsync(actorId, ct);
        await RequirePublishedAsync(issueId, ct);

        var comment = await _db.IssueComments
            .SingleOrDefaultAsync(x =>
                x.Id == commentId &&
                x.IssueId == issueId &&
                !x.IsInternal &&
                !x.IsDeleted, ct);

        if (comment == null)
            throw new KeyNotFoundException(
                "Comment not found.");

        if (comment.UserId != actorId)
            throw new UnauthorizedAccessException(
                "You may delete only your own comments.");

        comment.IsDeleted = true;
        comment.Content = "[Deleted]";
        comment.UpdatedAt = DateTime.UtcNow;

        await _db.SaveChangesAsync(ct);
    }
}
