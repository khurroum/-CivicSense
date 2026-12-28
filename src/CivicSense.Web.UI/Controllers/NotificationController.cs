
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

namespace CivicSense.Web.UI.Controllers
{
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
                unreadCount =
                    items.Count(x => !x.IsRead),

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
                    id, actorId);
            }
            catch (KeyNotFoundException)
            {
                return NotFound();
            }
            catch (UnauthorizedAccessException)
            {
                return Forbid();
            }

            string type =
                notification.NotificationType ?? "";

                        // CIVICSENSE_BATCH_H_NOTIFICATION_ROUTING

            if (notification.NotificationType ==
                    "ProviderApplicationSubmitted")
            {
                if (!User.IsInRole("Admin"))
                    return Forbid();

                return RedirectToAction(
                    "Queue",
                    "ProviderApplicationWorkflow");
            }

            if (notification.NotificationType ==
                    "PrivateServiceNeedsAdminReview")
            {
                if (!User.IsInRole("Admin"))
                    return Forbid();

                return RedirectToAction(
                    "Index",
                    "PrivateService");
            }

            if (notification.NotificationType ==
                    "ProviderApplicationApproved" ||
                notification.NotificationType ==
                    "ProviderApplicationRejected" ||
                notification.NotificationType ==
                    "ProviderApplicationReopened")
            {
                return RedirectToAction(
                    "Status",
                    "ProviderApplicationWorkflow");
            }

if (type == "ProviderAssignment" ||
                type == "PrivateQuoteAccepted" ||
                type == "PrivateQuoteDeclined")
            {
                return RedirectToAction(
                    "Index", "ServiceRequest");
            }

            // A waiting private request can now be assigned.
            if (type == NotificationTypes.ProviderNowAvailable)
            {
                if (!User.IsInRole("Admin"))
                    return Forbid();

                int? needId = await _db.Set<PrivateServiceNeed>()
                    .AsNoTracking()
                    .Where(x => x.IssueId == notification.IssueId)
                    .Select(x => (int?)x.Id)
                    .FirstOrDefaultAsync();

                return needId.HasValue
                    ? RedirectToAction("Details", "PrivateService",
                        new { id = needId.Value })
                    : RedirectToAction("Index", "PrivateService");
            }

            if (type == "PrivateServiceAssigned" ||
                type == "PrivateServiceRejected")
            {
                return RedirectToAction(
                    "MyIssues", "PrivateService");
            }

            if (type == "PrivateQuoteProposed")
            {
                if (notification.IssueId.HasValue)
                {
                    int? requestId =
                        await _db.ServiceRequests
                            .AsNoTracking()
                            .Where(x =>
                                x.IssueId ==
                                    notification.IssueId.Value &&
                                x.UserId == actorId)
                            .OrderByDescending(x => x.Id)
                            .Select(x => (int?)x.Id)
                            .FirstOrDefaultAsync();

                    if (requestId.HasValue)
                    {
                        return RedirectToAction(
                            "Details",
                            "Quotation",
                            new
                            {
                                requestId = requestId.Value
                            });
                    }
                }

                TempData["ErrorMessage"] =
                    "This quotation is no longer available.";

                return RedirectToAction(nameof(Index));
            }

                        // CIVICSENSE_FEEDBACK_NOTIFICATION_OPEN
            // Owner verification and MarkReadAsync already
            // occurred above in this action.
            if (string.Equals(
                notification.NotificationType,
                "FeedbackSubmitted",
                StringComparison.Ordinal))
            {
                if (!User.IsInRole("Admin"))
                    return Forbid();

                return RedirectToAction(
                    "All",
                    "Feedback");
            }

            // The reporter said the work is not complete.
            if (type == NotificationTypes.CompletionDisputed)
            {
                if (!User.IsInRole("Admin"))
                    return Forbid();

                int? privateNeedId =
                    await _db.Set<PrivateServiceNeed>()
                        .AsNoTracking()
                        .Where(x => x.IssueId == notification.IssueId)
                        .Select(x => (int?)x.Id)
                        .FirstOrDefaultAsync();

                if (privateNeedId.HasValue)
                {
                    return RedirectToAction(
                        "Details",
                        "PrivateService",
                        new { id = privateNeedId.Value });
                }

                return RedirectToAction(
                    "AdminQueue",
                    "IssueWorkflow");
            }

            if (!notification.IssueId.HasValue ||
                notification.IssueId.Value <= 0)
            {
                return RedirectToAction(nameof(Index));
            }

            int issueId = notification.IssueId.Value;

            var issue = await _db.Issues
                .AsNoTracking()
                .Where(x => x.Id == issueId)
                .Select(x => new
                {
                    x.Id,
                    x.ReporterId,
                    x.ModerationStatus,
                    x.Status,
                    x.IsArchived
                })
                .SingleOrDefaultAsync();

            if (issue == null)
            {
                TempData["ErrorMessage"] =
                    "The linked issue is unavailable.";

                return RedirectToAction(nameof(Index));
            }

            bool moderationRejected =
                issue.ModerationStatus ==
                    IssueModerationStatusLookup.Rejected;

            bool workflowRejected =
                issue.Status == IssueStatusLookup.Rejected;

            if ((moderationRejected || workflowRejected) &&
                issue.ReporterId == actorId)
            {
                return RedirectToAction(
                    nameof(RejectedIssue),
                    new { id = issueId });
            }

            if (issue.IsArchived)
            {
                TempData["ErrorMessage"] =
                    "This issue has been archived.";

                return RedirectToAction(nameof(Index));
            }

            if (type == "CommunityComment" ||
                type == "CommunityReply")
            {
                return RedirectToAction(
                    "Details", "Community",
                    new
                    {
                        id = issueId,
                        discussion = true,
                        commentId = notification.CommentId
                    });
            }

            if (type == NotificationTypes.VerifyCompletion)
            {
                return RedirectToAction(
                    "Details", "Issue",
                    new { id = issueId }, "verification");
            }

            return RedirectToAction(
                "Details", "Issue",
                new { id = issueId });
        }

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
                    x.Status,
                    x.ModerationStatus,
                    x.ModerationReason,
                    x.ModeratedAt,
                    x.IsArchived
                })
                .SingleOrDefaultAsync();

            if (issue == null)
                return NotFound();

            bool moderationRejected =
                issue.ModerationStatus ==
                    IssueModerationStatusLookup.Rejected;

            bool workflowRejected =
                issue.Status == IssueStatusLookup.Rejected;

            if (!moderationRejected && !workflowRejected)
            {
                if (issue.IsArchived)
                {
                    TempData["ErrorMessage"] =
                        "This issue is archived.";

                    return RedirectToAction(nameof(Index));
                }

                return RedirectToAction(
                    "Details", "Issue",
                    new { id });
            }

            ViewBag.IssueId = issue.Id;
            ViewBag.IssueTitle = issue.Title;
            ViewBag.IssueDescription = issue.Description;
            ViewBag.CreatedAt = issue.CreatedAt;
            ViewBag.ModeratedAt = issue.ModeratedAt;
            ViewBag.IsArchived = issue.IsArchived;
            ViewBag.CanEdit = !issue.IsArchived;

            string? reason = issue.ModerationReason;

            if (workflowRejected && !moderationRejected)
            {
                reason = await _db.IssueStatusHistories
                    .AsNoTracking()
                    .Where(x =>
                        x.IssueId == id &&
                        x.NewStatus ==
                            IssueStatusLookup.Rejected)
                    .OrderByDescending(x => x.ChangedAt)
                    .Select(x => x.Note)
                    .FirstOrDefaultAsync();
            }

            ViewBag.RejectionReason =
                string.IsNullOrWhiteSpace(reason)
                    ? "No detailed rejection reason was recorded."
                    : reason;

            Response.Headers.CacheControl =
                "private, no-store, max-age=0";

            return View();
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> MarkRead(int id)
        {
            if (id <= 0)
                return NotFound();

            try
            {
                await _notifications.MarkReadAsync(
                    id, ActorId);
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
                        item.Id, actorId);
                }
                catch (KeyNotFoundException)
                {
                    // Notification removed concurrently.
                }
            }

            TempData["SuccessMessage"] =
                "All notifications marked as read.";

            return RedirectToAction(nameof(Index));
        }
    }
}
