
using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Claims;
using System.Threading.Tasks;
using CivicSense.DataAccess;
using CivicSense.Entities;
using CivicSense.Facade.Interface;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace CivicSense.Web.UI.Controllers;

[Authorize]
public sealed class NotificationController : Controller
{
    private readonly INotificationService _notifications;
    private readonly IAntiforgery _antiforgery;
    private readonly ApplicationDbContext _db;

    public NotificationController(
        INotificationService notifications,
        IAntiforgery antiforgery,
        ApplicationDbContext db)
    {
        _notifications = notifications;
        _antiforgery = antiforgery;
        _db = db;
    }

    private int ActorId
    {
        get
        {
            string? raw = User.FindFirstValue(
                ClaimTypes.NameIdentifier);

            if (!int.TryParse(raw, out int id) || id <= 0)
            {
                throw new UnauthorizedAccessException(
                    "Invalid authentication session.");
            }

            return id;
        }
    }

    // ==========================================
    // NOTIFICATION CENTER
    // ==========================================

    [HttpGet]
    public async Task<IActionResult> Index()
    {
        var items = await _notifications.GetMineAsync(
            ActorId);

        Response.Headers.CacheControl =
            "private, no-store, max-age=0";

        return View(items
            .OrderByDescending(x => x.CreatedAt)
            .ToList());
    }

    // ==========================================
    // NOTIFICATION BELL DROPDOWN
    // ==========================================

    [HttpGet]
    public async Task<IActionResult> Preview()
    {
        var items = await _notifications.GetMineAsync(
            ActorId);

        string? token = _antiforgery
            .GetAndStoreTokens(HttpContext)
            .RequestToken;

        Response.Headers.CacheControl =
            "private, no-store, max-age=0";

        return Json(new
        {
            unreadCount = items.Count(x => !x.IsRead),

            requestVerificationToken = token,

            items = items
                .OrderByDescending(x => x.CreatedAt)
                .Take(8)
                .Select(x => new
                {
                    id = x.Id,
                    issueId = x.IssueId,
                    title = x.Title,
                    message = x.Message,
                    notificationType = x.NotificationType,
                    isRead = x.IsRead,
                    createdAt = x.CreatedAt
                })
                .ToList()
        });
    }

    // ==========================================
    // OPEN AND MARK READ
    // ==========================================

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Open(int id)
    {
        if (id <= 0)
            return NotFound();

        int actorId = ActorId;

        var notification = await _db.Notifications
            .AsNoTracking()
            .Where(x =>
                x.Id == id &&
                x.UserId == actorId)
            .Select(x => new
            {
                x.Id,
                x.IssueId,
                x.CommentId,
                x.NotificationType
            })
            .SingleOrDefaultAsync();

        if (notification == null)
            return NotFound();

        try
        {
            await _notifications.MarkReadAsync(
                notification.Id,
                actorId);
        }
        catch (KeyNotFoundException)
        {
            return NotFound();
        }
        catch (UnauthorizedAccessException)
        {
            return Forbid();
        }

        if (!notification.IssueId.HasValue ||
            notification.IssueId.Value <= 0)
        {
            return RedirectToAction(nameof(Index));
        }

        int issueId = notification.IssueId.Value;

        // Verify that the issue still exists.
        var issue = await _db.Issues
            .AsNoTracking()
            .Where(x => x.Id == issueId)
            .Select(x => new
            {
                x.Id,
                x.ReporterId,
                x.ModerationStatus,
                x.IsArchived
            })
            .SingleOrDefaultAsync();

        if (issue == null)
        {
            TempData["ErrorMessage"] =
                "The issue linked to this notification " +
                "is no longer available.";

            return RedirectToAction(nameof(Index));
        }

        // Rejected moderation submissions must remain
        // understandable to their original reporter.
        if (issue.ModerationStatus ==
                IssueModerationStatusLookup.Rejected &&
            issue.ReporterId == actorId)
        {
            return RedirectToAction(
                nameof(RejectedIssue),
                new { id = issueId });
        }

        // Archived issues may not be available through
        // the normal issue-details service.
        if (issue.IsArchived)
        {
            TempData["ErrorMessage"] =
                "This issue has been archived. " +
                "Its details are not currently available.";

            return RedirectToAction(nameof(Index));
        }

        bool isDiscussion =
            notification.NotificationType ==
                "CommunityComment" ||
            notification.NotificationType ==
                "CommunityReply";

        if (isDiscussion)
        {
            return RedirectToAction(
                "Details",
                "Community",
                new
                {
                    id = issueId,
                    discussion = true,
                    commentId = notification.CommentId
                });
        }

        return RedirectToAction(
            "Details",
            "Issue",
            new { id = issueId });
    }

    // ==========================================
    // REJECTED ISSUE DETAILS
    // ==========================================

    [HttpGet]
    [Authorize(Roles = "Resident")]
    public async Task<IActionResult> RejectedIssue(int id)
    {
        if (id <= 0)
            return NotFound();

        int actorId = ActorId;

        var issue = await _db.Issues
            .AsNoTracking()
            .Where(x =>
                x.Id == id &&
                x.ReporterId == actorId)
            .Select(x => new
            {
                x.Id,
                x.Title,
                x.Description,
                x.CreatedAt,
                x.ModerationStatus,
                x.ModerationReason,
                x.ModeratedAt,
                x.IsArchived
            })
            .SingleOrDefaultAsync();

        if (issue == null)
            return NotFound();

        // The rejection page is only for submissions
        // currently rejected by moderation.
        if (issue.ModerationStatus !=
            IssueModerationStatusLookup.Rejected)
        {
            if (issue.IsArchived)
            {
                TempData["ErrorMessage"] =
                    "This issue has been archived.";

                return RedirectToAction(nameof(Index));
            }

            return RedirectToAction(
                "Details",
                "Issue",
                new { id });
        }

        ViewBag.IssueId = issue.Id;
        ViewBag.IssueTitle = issue.Title;
        ViewBag.IssueDescription = issue.Description;
        ViewBag.CreatedAt = issue.CreatedAt;
        ViewBag.ModeratedAt = issue.ModeratedAt;
        ViewBag.IsArchived = issue.IsArchived;

        // Let the existing Edit action enforce its
        // own eligibility and authorization rules.
        ViewBag.CanEdit = !issue.IsArchived;

        ViewBag.RejectionReason =
            string.IsNullOrWhiteSpace(issue.ModerationReason)
                ? "No detailed rejection reason was recorded."
                : issue.ModerationReason;

        Response.Headers.CacheControl =
            "private, no-store, max-age=0";

        return View();
    }

    // ==========================================
    // MARK ONE NOTIFICATION READ
    // ==========================================

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> MarkRead(int id)
    {
        if (id <= 0)
            return NotFound();

        try
        {
            await _notifications.MarkReadAsync(
                id,
                ActorId);
        }
        catch (KeyNotFoundException)
        {
            return NotFound();
        }
        catch (UnauthorizedAccessException)
        {
            return Forbid();
        }

        TempData["SuccessMessage"] =
            "Notification marked as read.";

        return RedirectToAction(nameof(Index));
    }

    // ==========================================
    // MARK ALL MY NOTIFICATIONS READ
    // ==========================================

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> MarkAllRead()
    {
        int actorId = ActorId;

        var items = await _notifications.GetMineAsync(
            actorId);

        foreach (var item in items.Where(x => !x.IsRead))
        {
            try
            {
                await _notifications.MarkReadAsync(
                    item.Id,
                    actorId);
            }
            catch (KeyNotFoundException)
            {
                // The notification may have been
                // removed by another operation.
            }
        }

        TempData["SuccessMessage"] =
            "All notifications marked as read.";

        return RedirectToAction(nameof(Index));
    }
}
