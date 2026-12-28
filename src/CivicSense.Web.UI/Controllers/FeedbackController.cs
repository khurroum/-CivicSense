
using System;
using System.ComponentModel.DataAnnotations;
using System.Collections.Generic;
using System.Linq;
using System.Security.Claims;
using System.Threading.Tasks;
using CivicSense.DataAccess;
using CivicSense.Entities;
using CivicSense.Facade.DTOs;
using CivicSense.Facade.Interface;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace CivicSense.Web.UI.Controllers
{
    [Authorize]
    public sealed class FeedbackController : Controller
    {
        private const string FeedbackNotificationType =
            "FeedbackSubmitted";

        private readonly ApplicationDbContext _db;
        private readonly IPermissionService _permissions;

        public FeedbackController(
            ApplicationDbContext db,
            IPermissionService permissions)
        {
            _db = db;
            _permissions = permissions;
        }

        private int ActorId
        {
            get
            {
                string? raw = User.FindFirstValue(
                    ClaimTypes.NameIdentifier);

                if (!int.TryParse(raw, out int id) ||
                    id <= 0)
                {
                    throw new UnauthorizedAccessException(
                        "Invalid authentication session.");
                }

                return id;
            }
        }

        private Task<bool> AllowedAsync(string code)
        {
            return _permissions.HasPermissionAsync(
                ActorId, code);
        }

        // ========================================
        // RESIDENT: MY FEEDBACK
        // ========================================

        [HttpGet]
        [Authorize(Roles = "Resident")]
        public async Task<IActionResult> Index()
        {
            if (!await AllowedAsync(
                PermissionCodes.FeedbackViewOwn))
            {
                return Forbid();
            }

            int actorId = ActorId;

            var feedback = await _db.Feedbacks
                .AsNoTracking()
                .Include(x => x.Issue)
                .Where(x => x.UserId == actorId)
                .OrderByDescending(x => x.CreatedAt)
                .ToListAsync();

            var eligibleIssues = await _db.Issues
                .AsNoTracking()
                .Where(x =>
                    x.ReporterId == actorId &&
                    !x.IsArchived &&
                    (
                        x.Status == IssueStatusLookup.Resolved ||
                        _db.ServiceRequests.Any(r =>
                            r.IssueId == x.Id &&
                            r.UserId == actorId &&
                            r.Status ==
                                ServiceRequestStatusLookup.Completed)
                    ) &&
                    !_db.Feedbacks.Any(f =>
                        f.IssueId == x.Id &&
                        f.UserId == actorId))
                .OrderByDescending(x => x.CreatedAt)
                .ToListAsync();

            ViewBag.EligibleIssues = eligibleIssues;

            Response.Headers.CacheControl =
                "private, no-store, max-age=0";

            return View(feedback);
        }

        // ========================================
        // RESIDENT: FEEDBACK FORM
        // ========================================

        [HttpGet]
        [Authorize(Roles = "Resident")]
        public async Task<IActionResult> Create(int issueId)
        {
            if (!await AllowedAsync(
                PermissionCodes.FeedbackCreate))
            {
                return Forbid();
            }

            var issue = await GetEligibleIssueAsync(
                issueId, ActorId);

            if (issue == null)
                return NotFound();

            // Finished work is rated in "Verify completion".
            if (await IsVerifiedOnIssuePageAsync(issue))
            {
                return RedirectToAction(
                    "Details", "Issue",
                    new { id = issueId }, "verification");
            }

            bool submitted = await _db.Feedbacks
                .AsNoTracking()
                .AnyAsync(f =>
                    f.IssueId == issueId &&
                    f.UserId == ActorId);

            if (submitted)
            {
                TempData["ErrorMessage"] =
                    "You have already submitted feedback.";

                return RedirectToAction(nameof(Index));
            }

            ViewBag.IssueId = issue.Id;
            ViewBag.IssueTitle = issue.Title;

            return View(new FeedbackCreateDto
            {
                Rating = 5,
                IsResolutionConfirmed = true
            });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [Authorize(Roles = "Resident")]
        public async Task<IActionResult> Create(
            int issueId,
            FeedbackCreateDto model)
        {
            if (!await AllowedAsync(
                PermissionCodes.FeedbackCreate))
            {
                return Forbid();
            }

            int actorId = ActorId;

            var issue = await GetEligibleIssueAsync(
                issueId, actorId);

            if (issue == null)
                return NotFound();

            // Finished work is rated in "Verify completion".
            if (await IsVerifiedOnIssuePageAsync(issue))
            {
                return RedirectToAction(
                    "Details", "Issue",
                    new { id = issueId }, "verification");
            }

            if (model.Rating < 1 || model.Rating > 5)
            {
                ModelState.AddModelError(
                    nameof(model.Rating),
                    "Rating must be between 1 and 5.");
            }

            if (!ModelState.IsValid)
            {
                ViewBag.IssueId = issue.Id;
                ViewBag.IssueTitle = issue.Title;

                return View(model);
            }

            bool alreadySubmitted = await _db.Feedbacks
                .AsNoTracking()
                .AnyAsync(f =>
                    f.IssueId == issueId &&
                    f.UserId == actorId);

            if (alreadySubmitted)
            {
                ModelState.AddModelError(
                    string.Empty,
                    "You already submitted feedback for this issue.");

                ViewBag.IssueId = issue.Id;
                ViewBag.IssueTitle = issue.Title;

                return View(model);
            }

            DateTime now = DateTime.UtcNow;

            var feedback = new Feedback
            {
                IssueId = issueId,
                UserId = actorId,
                Rating = model.Rating,
                Comment = model.Comment?.Trim(),
                IsResolutionConfirmed =
                    model.IsResolutionConfirmed,
                CreatedAt = now
            };

            _db.Feedbacks.Add(feedback);

            // ========================================
            // NOTIFY EACH ACTIVE FULL ADMINISTRATOR
            // ========================================

            var adminIds = await _db.Users
                .AsNoTracking()
                .Where(u =>
                    u.IsActive &&
                    u.Role == UserRoleLookup.Admin)
                .Select(u => u.Id)
                .ToListAsync();

            foreach (int adminId in adminIds)
            {
                _db.Notifications.Add(
                    CreateAdminNotification(
                        adminId,
                        issueId,
                        issue.Title,
                        model.Rating,
                        model.IsResolutionConfirmed,
                        now));
            }

            // Feedback and notifications are saved
            // together in one SaveChanges transaction.
            try
            {
                await _db.SaveChangesAsync();
            }
            catch (DbUpdateException)
            {
                ModelState.AddModelError(
                    string.Empty,
                    "Feedback could not be saved. " +
                    "It may already have been submitted.");

                ViewBag.IssueId = issue.Id;
                ViewBag.IssueTitle = issue.Title;

                return View(model);
            }

            TempData["SuccessMessage"] =
                "Thank you. Your feedback was saved.";

            return RedirectToAction(nameof(Index));
        }

        // ========================================
        // ADMIN: REVIEW ALL FEEDBACK
        // ========================================

        [HttpGet]
        [Authorize(Roles = "Admin")]
        public async Task<IActionResult> All()
        {
            if (!await AllowedAsync(
                PermissionCodes.FeedbackModerate))
            {
                return Forbid();
            }

            var feedback = await _db.Feedbacks
                .AsNoTracking()
                .Include(x => x.Issue)
                .Include(x => x.User)
                .OrderByDescending(x => x.CreatedAt)
                .ToListAsync();

            Response.Headers.CacheControl =
                "private, no-store, max-age=0";

            return View(feedback);
        }

        // ========================================
        // ADMIN: NOTIFY ABOUT PREVIOUS FEEDBACK
        // ========================================

        [HttpPost]
        [ValidateAntiForgeryToken]
        [Authorize(Roles = "Admin")]
        public async Task<IActionResult>
            SyncAdminNotifications()
        {
            if (!await AllowedAsync(
                PermissionCodes.FeedbackModerate))
            {
                return Forbid();
            }

            var admins = await _db.Users
                .AsNoTracking()
                .Where(u =>
                    u.IsActive &&
                    u.Role == UserRoleLookup.Admin)
                .Select(u => u.Id)
                .ToListAsync();

            var feedbacks = await _db.Feedbacks
                .AsNoTracking()
                .Select(f => new
                {
                    f.IssueId,
                    f.Rating,
                    f.IsResolutionConfirmed,
                    f.CreatedAt,
                    IssueTitle = f.Issue.Title
                })
                .ToListAsync();

            // One notification per issue per Admin.
            // This avoids sending duplicate notifications
            // when Admin presses the sync button again.
            var existing = await _db.Notifications
                .AsNoTracking()
                .Where(n =>
                    n.NotificationType ==
                        FeedbackNotificationType &&
                    n.IssueId.HasValue)
                .Select(n => new
                {
                    n.UserId,
                    n.IssueId
                })
                .ToListAsync();

            var existingKeys = new HashSet<(int, int)>(
                existing.Select(n => (
                    n.UserId,
                    n.IssueId!.Value)));

            int added = 0;

            foreach (int adminId in admins)
            {
                foreach (var feedback in feedbacks)
                {
                    if (!existingKeys.Add((
                        adminId, feedback.IssueId)))
                    {
                        continue;
                    }

                    _db.Notifications.Add(
                        CreateAdminNotification(
                            adminId,
                            feedback.IssueId,
                            feedback.IssueTitle,
                            feedback.Rating,
                            feedback.IsResolutionConfirmed,
                            feedback.CreatedAt));

                    added++;
                }
            }

            if (added > 0)
                await _db.SaveChangesAsync();

            TempData["SuccessMessage"] =
                $"{added} missing Admin feedback " +
                "notification(s) created.";

            return RedirectToAction(nameof(All));
        }

        // ========================================
        // PRIVATE HELPERS
        // ========================================

        private static Notification CreateAdminNotification(
            int adminId,
            int issueId,
            string issueTitle,
            int rating,
            bool confirmed,
            DateTime createdAt)
        {
            string safeTitle =
                issueTitle?.Trim() ?? "Issue";

            if (safeTitle.Length > 100)
                safeTitle = safeTitle[..100];

            return new Notification
            {
                UserId = adminId,
                IssueId = issueId,
                Title = "New Resident Feedback",
                Message =
                    $"Issue #{issueId}: {safeTitle}. " +
                    $"Rating: {rating}/5. " +
                    (confirmed
                        ? "Resident confirmed resolution."
                        : "Resident did not confirm resolution."),
                NotificationType =
                    FeedbackNotificationType,
                IsRead = false,
                CreatedAt = createdAt
            };
        }

        private async Task<bool> IsVerifiedOnIssuePageAsync(
            Issue issue)
        {
            if (issue.IssueType == IssueTypeLookup.PublicCivic)
                return issue.Status == IssueStatusLookup.Resolved;

            // Private work assigned by an administrator.
            return await _db.Set<PrivateServiceNeed>()
                .AnyAsync(x =>
                    x.IssueId == issue.Id &&
                    x.Status == PrivateServiceNeed.Assigned);
        }

        private Task<Issue?> GetEligibleIssueAsync(
            int issueId,
            int actorId)
        {
            if (issueId <= 0)
                return Task.FromResult<Issue?>(null);

            return _db.Issues
                .AsNoTracking()
                .FirstOrDefaultAsync(x =>
                    x.Id == issueId &&
                    x.ReporterId == actorId &&
                    !x.IsArchived &&
                    (
                        x.Status == IssueStatusLookup.Resolved ||
                        _db.ServiceRequests.Any(r =>
                            r.IssueId == x.Id &&
                            r.UserId == actorId &&
                            r.Status ==
                                ServiceRequestStatusLookup.Completed)
                    ));
        }
    }
}
