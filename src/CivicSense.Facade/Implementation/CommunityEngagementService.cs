
using System.ComponentModel.DataAnnotations;
using CivicSense.DataAccess;
using CivicSense.Entities;
using CivicSense.Facade.DTOs;
using CivicSense.Facade.Interface;
using Microsoft.EntityFrameworkCore;

namespace CivicSense.Facade.Implementation;

public sealed class CommunityEngagementService
    : ICommunityEngagementService
{
    private const int MaxVisibleComments = 50;
    private const int MaxCommentLength = 2000;

    private readonly ApplicationDbContext _db;
    private readonly IIssueConfirmationService _confirmations;
    private readonly IIssueCommentService _comments;

    public CommunityEngagementService(
        ApplicationDbContext db,
        IIssueConfirmationService confirmations,
        IIssueCommentService comments)
    {
        _db = db;
        _confirmations = confirmations;
        _comments = comments;
    }

    private async Task RequireActiveUserAsync(
        int actorId,
        CancellationToken ct)
    {
        bool active = await _db.Users
            .AsNoTracking()
            .AnyAsync(
                x => x.Id == actorId && x.IsActive,
                ct);

        if (!active)
        {
            throw new UnauthorizedAccessException(
                "An active account is required.");
        }
    }

    private async Task RequireResidentAsync(
        int actorId,
        CancellationToken ct)
    {
        bool resident = await _db.Users
            .AsNoTracking()
            .AnyAsync(
                x => x.Id == actorId &&
                     x.IsActive &&
                     x.Role == UserRoleLookup.Resident,
                ct);

        if (!resident)
        {
            throw new UnauthorizedAccessException(
                "Only residents can participate.");
        }
    }

    // Uses the same publication rule as
    // the existing IssueAccess service.
    private async Task<bool> IsPublishedAsync(
        int issueId,
        CancellationToken ct)
    {
        if (issueId <= 0)
        {
            return false;
        }

        var issue = await _db.Issues
            .AsNoTracking()
            .SingleOrDefaultAsync(
                x => x.Id == issueId,
                ct);

        return issue != null &&
               IssueAccess.IsPublished(issue);
    }

    private async Task RequirePublishedAsync(
        int issueId,
        CancellationToken ct)
    {
        if (!await IsPublishedAsync(issueId, ct))
        {
            throw new KeyNotFoundException(
                "This report is not available in the community.");
        }
    }

    public async Task<CommunityEngagementDto?> GetAsync(
        int issueId,
        int actorId,
        CancellationToken cancellationToken = default)
    {
        await RequireActiveUserAsync(
            actorId,
            cancellationToken);

        if (!await IsPublishedAsync(
            issueId,
            cancellationToken))
        {
            return null;
        }

        int confirmedCount =
            await _db.IssueConfirmations
                .AsNoTracking()
                .CountAsync(
                    x => x.IssueId == issueId &&
                         x.IsConfirmed,
                    cancellationToken);

        bool currentUserConfirmed =
            await _db.IssueConfirmations
                .AsNoTracking()
                .AnyAsync(
                    x => x.IssueId == issueId &&
                         x.UserId == actorId &&
                         x.IsConfirmed,
                    cancellationToken);

        // Public discussion must never display
        // internal or soft-deleted comments.
        var publicComments = _db.IssueComments
            .AsNoTracking()
            .Where(x =>
                x.IssueId == issueId &&
                !x.IsInternal &&
                !x.IsDeleted);

        int commentCount =
            await publicComments.CountAsync(
                cancellationToken);

        // Read the latest 50 public comments.
        // Do not project author account details.
        var recentComments = await publicComments
            .OrderByDescending(x => x.CreatedAt)
            .ThenByDescending(x => x.Id)
            .Take(MaxVisibleComments)
            .Select(x => new CommunityPublicCommentDto
            {
                Id = x.Id,
                Content = x.Content,
                CreatedAt = x.CreatedAt
            })
            .ToListAsync(cancellationToken);

        recentComments.Reverse();

        return new CommunityEngagementDto
        {
            IssueId = issueId,
            ConfirmationCount = confirmedCount,
            CurrentUserConfirmed = currentUserConfirmed,
            PublicCommentCount = commentCount,
            Comments = recentComments
        };
    }

    public async Task SetConfirmationAsync(
        int issueId,
        int actorId,
        bool confirmed,
        CancellationToken cancellationToken = default)
    {
        await RequireResidentAsync(
            actorId,
            cancellationToken);

        await RequirePublishedAsync(
            issueId,
            cancellationToken);

        // Existing service controls:
        // - Resident-only confirmations
        // - Existing confirmation updates
        // - Published issue requirement
        //
        // The database has a unique index on
        // (IssueId, UserId).
        await _confirmations.ConfirmAsync(
            issueId,
            actorId,
            confirmed);
    }

    public async Task AddPublicCommentAsync(
        int issueId,
        int actorId,
        string? content,
        CancellationToken cancellationToken = default)
    {
        await RequireResidentAsync(
            actorId,
            cancellationToken);

        await RequirePublishedAsync(
            issueId,
            cancellationToken);

        string text = content?.Trim() ?? string.Empty;

        if (text.Length == 0)
        {
            throw new ValidationException(
                "Please write a comment.");
        }

        if (text.Length > MaxCommentLength)
        {
            throw new ValidationException(
                "Comments cannot exceed 2000 characters.");
        }

        // Never accept IsInternal from a
        // community-page form.
        // It is always forced to false here.
        await _comments.AddAsync(
            issueId,
            actorId,
            new CommentCreateDto
            {
                Content = text,
                IsInternal = false
            });
    }
}

