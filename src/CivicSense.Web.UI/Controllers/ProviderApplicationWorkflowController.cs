
using System;
using System.Linq;
using System.Security.Claims;
using System.Threading.Tasks;
using CivicSense.DataAccess;
using CivicSense.Entities;
using CivicSense.Facade.Interface;
using CivicSense.Web.UI.Security;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace CivicSense.Web.UI.Controllers
{
    [Authorize]
    public sealed class ProviderApplicationWorkflowController
        : Controller
    {
        private readonly ApplicationDbContext _db;
        private readonly IPermissionService _permissions;
        private readonly AdminWorkflowNotifier _notifier;

        public ProviderApplicationWorkflowController(
            ApplicationDbContext db,
            IPermissionService permissions,
            AdminWorkflowNotifier notifier)
        {
            _db = db;
            _permissions = permissions;
            _notifier = notifier;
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

        // =======================================
        // ADMIN: PROVIDER APPLICATION QUEUE
        // =======================================

        [HttpGet]
        [Authorize(Roles = "Admin")]
        public async Task<IActionResult> Queue()
        {
            if (!await AllowedAsync(
                PermissionCodes.ProvidersReview))
            {
                return Forbid();
            }

            var applications = await _db.ServiceProviders
                .AsNoTracking()
                .Include(x => x.User)
                .OrderBy(x => x.IsVerified)
                .ThenByDescending(x => x.CreatedAt)
                .Take(300)
                .ToListAsync();

            ViewData["Title"] = "Provider Applications";

            Response.Headers.CacheControl =
                "private, no-store, max-age=0";

            return View(applications);
        }

        // =======================================
        // ADMIN: OPEN USER MANAGEMENT
        // =======================================

        [HttpGet]
        [Authorize(Roles = "Admin")]
        public async Task<IActionResult> TakeAction(int id)
        {
            if (!await AllowedAsync(
                PermissionCodes.ManageAccess))
            {
                return Forbid();
            }

            var userId = await _db.ServiceProviders
                .AsNoTracking()
                .Where(x => x.Id == id)
                .Select(x => (int?)x.UserId)
                .FirstOrDefaultAsync();

            if (!userId.HasValue)
                return NotFound();

            return RedirectToAction(
                "EditUser",
                "AccessAdmin",
                new { id = userId.Value });
        }

        // =======================================
        // ADMIN: APPROVE
        // =======================================

        [HttpPost]
        [ValidateAntiForgeryToken]
        [Authorize(Roles = "Admin")]
        public async Task<IActionResult> Approve(int id)
        {
            if (!await AllowedAsync(
                PermissionCodes.ProvidersVerify))
            {
                return Forbid();
            }

            var provider = await _db.ServiceProviders
                .Include(x => x.User)
                .FirstOrDefaultAsync(x => x.Id == id);

            if (provider == null)
                return NotFound();

            if (!provider.User.IsActive)
            {
                TempData["ErrorMessage"] =
                    "The applicant's user account is inactive.";

                return RedirectToAction(nameof(Queue));
            }

            if (provider.IsVerified)
            {
                TempData["SuccessMessage"] =
                    "This provider is already verified.";

                return RedirectToAction(nameof(Queue));
            }

            // Batch E eligibility logic:
            // Service Provider must be a Resident-based
            // custom role, not an ordinary Staff role.
            bool correctRole =
                await ProviderEligibility.HasProviderRoleAsync(
                    _db,
                    provider.UserId);

            bool canProcess =
                await _permissions.HasPermissionAsync(
                    provider.UserId,
                    PermissionCodes.ServicesProcess);

            if (!correctRole || !canProcess)
            {
                TempData["ErrorMessage"] =
                    "First use Take Action to assign the " +
                    "Resident-based Service Provider role " +
                    "and grant Services.Process permission.";

                return RedirectToAction(nameof(Queue));
            }

            DateTime now = DateTime.UtcNow;

            provider.IsVerified = true;
            provider.IsActive = true;
            provider.ApplicationRejectionReason = null;
            provider.ApplicationReviewedById = ActorId;
            provider.ApplicationReviewedAt = now;

            _db.Notifications.Add(new Notification
            {
                UserId = provider.UserId,
                IssueId = null,
                Title = "Provider application approved",
                Message =
                    "Your service provider application " +
                    "has been approved. You can now " +
                    "receive eligible Admin assignments.",
                NotificationType =
                    "ProviderApplicationApproved",
                CreatedAt = now
            });

            await _db.SaveChangesAsync();

            await _notifier.NotifyProviderAvailableAsync(
                provider.UserId, _permissions);

            TempData["SuccessMessage"] =
                "Provider verified and Resident notified.";

            return RedirectToAction(nameof(Queue));
        }

        // =======================================
        // ADMIN: REJECT WITH A REASON
        // =======================================

        [HttpPost]
        [ValidateAntiForgeryToken]
        [Authorize(Roles = "Admin")]
        public async Task<IActionResult> Reject(
            int id,
            string? reason)
        {
            if (!await AllowedAsync(
                PermissionCodes.ProvidersVerify))
            {
                return Forbid();
            }

            reason = reason?.Trim();

            if (string.IsNullOrWhiteSpace(reason) ||
                reason.Length < 10 ||
                reason.Length > 1000)
            {
                TempData["ErrorMessage"] =
                    "Enter a rejection reason containing " +
                    "10 to 1,000 characters.";

                return RedirectToAction(nameof(Queue));
            }

            var provider = await _db.ServiceProviders
                .FirstOrDefaultAsync(x => x.Id == id);

            if (provider == null)
                return NotFound();

            // Application rejection is for applicants.
            // Removing verification from an approved
            // provider requires a separate offboarding
            // process, not this rejection button.
            if (provider.IsVerified)
            {
                TempData["ErrorMessage"] =
                    "This provider is already approved. " +
                    "Use provider management for deactivation.";

                return RedirectToAction(nameof(Queue));
            }

            // Never strand an unfinished service job.
            bool activeWork = await _db.ServiceRequests
                .AnyAsync(x =>
                    x.ServiceProviderId == id &&
                    (
                        x.Status ==
                            ServiceRequestStatusLookup.Pending ||
                        x.Status ==
                            ServiceRequestStatusLookup.Accepted ||
                        x.Status ==
                            ServiceRequestStatusLookup.InProgress
                    ));

            if (activeWork)
            {
                TempData["ErrorMessage"] =
                    "This provider has unfinished work. " +
                    "Reassign or complete that work first.";

                return RedirectToAction(nameof(Queue));
            }

            DateTime now = DateTime.UtcNow;

            provider.IsVerified = false;
            provider.IsActive = false;
            provider.ApplicationRejectionReason = reason;
            provider.ApplicationReviewedById = ActorId;
            provider.ApplicationReviewedAt = now;

            _db.Notifications.Add(new Notification
            {
                UserId = provider.UserId,
                IssueId = null,
                Title = "Provider application rejected",
                Message =
                    "Your provider application was rejected. " +
                    "Open My Application Status to read " +
                    "the Admin's explanation.",
                NotificationType =
                    "ProviderApplicationRejected",
                CreatedAt = now
            });

            await _db.SaveChangesAsync();

            TempData["SuccessMessage"] =
                "Application rejected with an explanation. " +
                "The Resident has been notified.";

            return RedirectToAction(nameof(Queue));
        }

        // =======================================
        // ADMIN: REOPEN A REJECTED APPLICATION
        // =======================================

        [HttpPost]
        [ValidateAntiForgeryToken]
        [Authorize(Roles = "Admin")]
        public async Task<IActionResult> Reopen(int id)
        {
            if (!await AllowedAsync(
                PermissionCodes.ProvidersVerify))
            {
                return Forbid();
            }

            var provider = await _db.ServiceProviders
                .FirstOrDefaultAsync(x => x.Id == id);

            if (provider == null)
                return NotFound();

            if (provider.IsVerified)
            {
                TempData["ErrorMessage"] =
                    "An approved provider is not a " +
                    "rejected application.";

                return RedirectToAction(nameof(Queue));
            }

            if (string.IsNullOrWhiteSpace(
                provider.ApplicationRejectionReason))
            {
                TempData["ErrorMessage"] =
                    "Only rejected applications can be reopened.";

                return RedirectToAction(nameof(Queue));
            }

            DateTime now = DateTime.UtcNow;

            provider.ApplicationRejectionReason = null;
            provider.ApplicationReviewedById = null;
            provider.ApplicationReviewedAt = null;
            provider.IsActive = true;

            _db.Notifications.Add(new Notification
            {
                UserId = provider.UserId,
                IssueId = null,
                Title = "Provider application reopened",
                Message =
                    "Admin reopened your provider application. " +
                    "It is now awaiting another review.",
                NotificationType =
                    "ProviderApplicationReopened",
                CreatedAt = now
            });

            await _db.SaveChangesAsync();

            TempData["SuccessMessage"] =
                "Application reopened for review.";

            return RedirectToAction(nameof(Queue));
        }

        // =======================================
        // ADMIN: BACKFILL OLDER NOTIFICATIONS
        // =======================================

        [HttpPost]
        [ValidateAntiForgeryToken]
        [Authorize(Roles = "Admin")]
        public async Task<IActionResult>
            SyncPendingNotifications()
        {
            if (!await AllowedAsync(
                PermissionCodes.ProvidersReview))
            {
                return Forbid();
            }

            int created =
                await _notifier.SyncPendingAsync();

            TempData["SuccessMessage"] =
                $"{created} missing Admin notification(s) created.";

            return RedirectToAction(nameof(Queue));
        }

        // =======================================
        // RESIDENT: OWN APPLICATION STATUS
        // =======================================

        [HttpGet]
        [Authorize(Roles = "Resident")]
        public async Task<IActionResult> Status()
        {
            var provider = await _db.ServiceProviders
                .AsNoTracking()
                .FirstOrDefaultAsync(x =>
                    x.UserId == ActorId);

            Response.Headers.CacheControl =
                "private, no-store, max-age=0";

            return View(provider);
        }
    }
}
