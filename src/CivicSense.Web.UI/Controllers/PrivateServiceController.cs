
using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Data;
using System.Linq;
using System.Security.Claims;
using System.Threading.Tasks;
using CivicSense.DataAccess;
using CivicSense.Entities;
using CivicSense.Facade.Interface;
using CivicSense.Web.UI.Models;
using CivicSense.Web.UI.Security;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace CivicSense.Web.UI.Controllers
{
    [Authorize]
    public sealed class PrivateServiceController : Controller
    {
        private readonly ApplicationDbContext _db;
        private readonly IPermissionService _permissions;

        public PrivateServiceController(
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
                var raw = User.FindFirstValue(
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

        private static readonly string[] DefaultTypes =
        {
            "Plumbing",
            "Electrical",
            "Cleaning",
            "Appliance Repair",
            "Painting",
            "Carpentry",
            "Home Maintenance"
        };

        // ======================================
        // RESIDENT: MY PRIVATE ISSUES
        // ======================================

        [HttpGet]
        [Authorize(Roles = "Resident")]
        public async Task<IActionResult> MyIssues(
            [FromServices] IWorkQueueService queue,
            [FromServices] IIssueVerificationService verification)
        {
            if (!await AllowedAsync(
                PermissionCodes.ServicesViewOwn))
            {
                return Forbid();
            }

            var issues = await _db.Issues
                .AsNoTracking()
                .Include(i => i.PrivateServiceNeed)
                .Where(i =>
                    i.ReporterId == ActorId &&
                    i.IssueType ==
                        IssueTypeLookup.PersonalPrivate &&
                    !i.IsArchived)
                .OrderByDescending(i => i.CreatedAt)
                .ToListAsync();

            var places =
                await queue.GetIssuePlacesAsync(ActorId);

            var states =
                await verification.GetMyStatesAsync(ActorId);

            var model = issues.Select(i =>
                new PrivateIssueSelectionViewModel
                {
                    Issue = i,
                    Need = i.PrivateServiceNeed,
                    Place = places.GetValueOrDefault(i.Id),
                    Verification = states.GetValueOrDefault(i.Id)
                }).ToList();

            return View(model);
        }

        // ======================================
        // RESIDENT: CHOOSE CATEGORY
        // ======================================

        [HttpGet]
        [Authorize(Roles = "Resident")]
        public async Task<IActionResult> SelectType(
            int issueId)
        {
            if (!await AllowedAsync(
                PermissionCodes.ServicesRequest))
            {
                return Forbid();
            }

            var issue =
                await GetOwnedPrivateIssueAsync(issueId);

            if (issue == null)
            {
                return NotFound();
            }

            bool exists = await _db
                .Set<PrivateServiceNeed>()
                .AsNoTracking()
                .AnyAsync(n => n.IssueId == issueId);

            if (exists)
            {
                return RedirectToAction(nameof(MyIssues));
            }

            return View(new PrivateServiceSelectionViewModel
            {
                IssueId = issue.Id,
                IssueTitle = issue.Title,
                AvailableTypes =
                    await GetServiceTypesAsync()
            });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [Authorize(Roles = "Resident")]
        public async Task<IActionResult> SelectType(
            PrivateServiceSelectionViewModel model)
        {
            if (!await AllowedAsync(
                PermissionCodes.ServicesRequest))
            {
                return Forbid();
            }

            var issue =
                await GetOwnedPrivateIssueAsync(
                    model.IssueId);

            if (issue == null)
            {
                return NotFound();
            }

            var types = await GetServiceTypesAsync();

            string selected =
                (model.ServiceType ?? "").Trim();

            bool isCustom = selected.Equals(
                "Other",
                StringComparison.OrdinalIgnoreCase);

            string requestedType = isCustom
                ? (model.CustomServiceType ?? "").Trim()
                : selected;

            if (string.IsNullOrWhiteSpace(requestedType) ||
                requestedType.Length > 100)
            {
                ModelState.AddModelError(
                    nameof(model.ServiceType),
                    "Enter a valid service category " +
                    "up to 100 characters.");
            }

            if (!isCustom &&
                !types.Contains(
                    selected,
                    StringComparer.OrdinalIgnoreCase))
            {
                ModelState.AddModelError(
                    nameof(model.ServiceType),
                    "Select an available category " +
                    "or use Other.");
            }

            if (!ModelState.IsValid)
            {
                model.IssueTitle = issue.Title;
                model.AvailableTypes = types;

                return View(model);
            }

            bool alreadySaved = await _db
                .Set<PrivateServiceNeed>()
                .AsNoTracking()
                .AnyAsync(n =>
                    n.IssueId == issue.Id);

            if (alreadySaved)
            {
                TempData["ErrorMessage"] =
                    "This issue already has a " +
                    "service requirement.";

                return RedirectToAction(nameof(MyIssues));
            }

            _db.Set<PrivateServiceNeed>().Add(
                new PrivateServiceNeed
                {
                    IssueId = issue.Id,
                    RequestedServiceType = requestedType,
                    IsCustomType = isCustom,
                    Status = PrivateServiceNeed.Pending,
                    CreatedAt = DateTime.UtcNow
                });

            try
            {
                await _db.SaveChangesAsync();
            }
            catch (DbUpdateException)
            {
                return Conflict(
                    "The requirement could not be saved. " +
                    "Check My Private Issues before retrying.");
            }

            TempData["SuccessMessage"] =
                "Requirement submitted for Admin review.";

            return RedirectToAction(nameof(MyIssues));
        }

        private Task<Issue?> GetOwnedPrivateIssueAsync(
            int issueId)
        {
            if (issueId <= 0)
            {
                return Task.FromResult<Issue?>(null);
            }

            return _db.Issues
                .AsNoTracking()
                .FirstOrDefaultAsync(i =>
                    i.Id == issueId &&
                    i.ReporterId == ActorId &&
                    i.IssueType ==
                        IssueTypeLookup.PersonalPrivate &&
                    !i.IsArchived);
        }

        private async Task<List<string>>
            GetServiceTypesAsync()
        {
            var types = await ProviderEligibility
                .Eligible(_db)
                .AsNoTracking()
                .Select(p => p.ServiceType)
                .Distinct()
                .ToListAsync();

            return DefaultTypes
                .Concat(types)
                .Where(t => !string.IsNullOrWhiteSpace(t))
                .Select(t => t.Trim())
                .Distinct(
                    StringComparer.OrdinalIgnoreCase)
                .OrderBy(t => t)
                .ToList();
        }

        // ======================================
        // ADMIN: PRIVATE ISSUE REVIEW QUEUE
        // ======================================

        [HttpGet]
        [Authorize(Roles = "Admin")]
        public async Task<IActionResult> Index()
        {
            if (!await AllowedAsync(
                PermissionCodes.ProvidersReview))
            {
                return Forbid();
            }

            var needs = await _db
                .Set<PrivateServiceNeed>()
                .AsNoTracking()
                .Include(n => n.Issue)
                    .ThenInclude(i => i.Reporter)
                // New requests, then waiting ones, then the rest.
                .OrderBy(n =>
                    n.Status == PrivateServiceNeed.Pending ? 0 :
                    n.Status ==
                        PrivateServiceNeed.WaitingForProvider ? 1 :
                    n.Status + 1)
                .ThenByDescending(n => n.CreatedAt)
                .ToListAsync();

            // The resident said that this work is not complete.
            var disputedIds = (await _db.IssueVerifications
                .AsNoTracking()
                .Where(v =>
                    !v.IsComplete &&
                    v.AdminDecision == null &&
                    v.Issue.IssueType ==
                        IssueTypeLookup.PersonalPrivate &&
                    !v.Issue.IsArchived)
                .Select(v => v.IssueId)
                .ToListAsync())
                .ToHashSet();

            ViewBag.DisputedIds = disputedIds;

            needs = needs
                .OrderByDescending(n =>
                    disputedIds.Contains(n.IssueId))
                .ToList();

            // Waiting requests in these categories can be assigned.
            ViewBag.AvailableTypes = (await ProviderEligibility
                .Eligible(_db)
                .AsNoTracking()
                .Select(p => p.ServiceType)
                .Distinct()
                .ToListAsync())
                .ToHashSet(StringComparer.OrdinalIgnoreCase);

            return View(needs);
        }

        // ======================================
        // ADMIN: MATCHING PROVIDERS
        // ======================================

        [HttpGet]
        [Authorize(Roles = "Admin")]
        public async Task<IActionResult> Details(
            int id,
            [FromServices] IWorkQueueService queue,
            [FromServices] IIssueVerificationService verification)
        {
            if (!await AllowedAsync(
                PermissionCodes.ProvidersReview))
            {
                return Forbid();
            }

            var need = await _db
                .Set<PrivateServiceNeed>()
                .AsNoTracking()
                .Include(n => n.Issue)
                    .ThenInclude(i => i.Reporter)
                .FirstOrDefaultAsync(n => n.Id == id);

            if (need == null)
            {
                return NotFound();
            }

            var candidates = await ProviderEligibility
                .Eligible(_db)
                .AsNoTracking()
                .Where(p =>
                    p.UserId != need.Issue.ReporterId &&
                    p.ServiceType ==
                        need.RequestedServiceType)
                .OrderBy(p => p.BusinessName)
                .ToListAsync();

            // The Admin should only see assignable
            // providers. Individual permission denial
            // takes precedence over the role.
            var matching =
                new List<CivicSense.Entities.ServiceProvider>();

            foreach (var provider in candidates)
            {
                bool canProcess =
                    await _permissions.HasPermissionAsync(
                        provider.UserId,
                        PermissionCodes.ServicesProcess);

                if (canProcess)
                {
                    matching.Add(provider);
                }
            }

            var jobs = (await queue.GetProviderQueuesAsync(
                    matching.Select(p => p.Id).ToArray()))
                .ToLookup(x => x.WorkerId);

            return View(new PrivateServiceReviewViewModel
            {
                Need = need,

                // The provider with the least open work first.
                MatchingProviders = matching
                    .OrderBy(p => jobs[p.Id].Count())
                    .ThenBy(p => p.BusinessName)
                    .ToList(),

                Jobs = jobs,

                Verification = need.Issue.IsArchived
                    ? new()
                    : await verification.GetAsync(
                        need.IssueId, ActorId)
            });
        }

        // ======================================
        // ADMIN: ASSIGN A MATCHING PROVIDER
        // ======================================

        [HttpPost]
        [ValidateAntiForgeryToken]
        [Authorize(Roles = "Admin")]
        public async Task<IActionResult> Assign(
            int id,
            int providerId)
        {
            if (!await AllowedAsync(
                PermissionCodes.ProvidersAssign))
            {
                return Forbid();
            }

            if (id <= 0 || providerId <= 0)
            {
                return NotFound();
            }

            await using var transaction =
                await _db.Database.BeginTransactionAsync(
                    IsolationLevel.Serializable);

            var need = await _db
                .Set<PrivateServiceNeed>()
                .Include(n => n.Issue)
                .FirstOrDefaultAsync(n => n.Id == id);

            if (need == null)
            {
                return NotFound();
            }

            if (!need.IsOpen)
            {
                TempData["ErrorMessage"] =
                    "This requirement has already " +
                    "been reviewed.";

                return RedirectToAction(
                    nameof(Details), new { id });
            }

            if (need.Issue.IsArchived ||
                need.Issue.IssueType !=
                    IssueTypeLookup.PersonalPrivate)
            {
                return BadRequest(
                    "The linked private issue " +
                    "is not eligible for assignment.");
            }

            var provider = await ProviderEligibility
                .Eligible(_db)
                .FirstOrDefaultAsync(p =>
                    p.Id == providerId &&
                    p.UserId != need.Issue.ReporterId &&
                    p.ServiceType ==
                        need.RequestedServiceType);

            if (provider == null)
            {
                TempData["ErrorMessage"] =
                    "The selected provider is not " +
                    "currently eligible.";

                return RedirectToAction(
                    nameof(Details), new { id });
            }

            bool canProcess =
                await _permissions.HasPermissionAsync(
                    provider.UserId,
                    PermissionCodes.ServicesProcess);

            if (!canProcess)
            {
                TempData["ErrorMessage"] =
                    "The provider does not have " +
                    "service-processing permission.";

                return RedirectToAction(
                    nameof(Details), new { id });
            }

            // A request that was rejected, withdrawn or needs more
            // work from somebody else does not stop the issue from going to another provider.
            bool existingRequest = await _db.ServiceRequests
                .AnyAsync(r =>
                    r.IssueId == need.IssueId &&
                    r.Status !=
                        ServiceRequestStatusLookup.Rejected &&
                    r.Status !=
                        ServiceRequestStatusLookup.Completed &&
                    r.Status !=
                        ServiceRequestStatusLookup.Cancelled);

            if (existingRequest)
            {
                TempData["ErrorMessage"] =
                    "This issue already has a " +
                    "service request.";

                return RedirectToAction(
                    nameof(Details), new { id });
            }

            DateTime now = DateTime.UtcNow;

            var request = new ServiceRequest
            {
                UserId = need.Issue.ReporterId,
                ServiceProviderId = provider.Id,
                IssueId = need.IssueId,
                Description = need.Issue.Description,
                ServiceAddress = need.Issue.Address,
                Status = ServiceRequestStatusLookup.Pending,
                CreatedAt = now
            };

            _db.ServiceRequests.Add(request);
            await _db.SaveChangesAsync();

            need.Status = PrivateServiceNeed.Assigned;
            need.AssignedProviderId = provider.Id;
            need.ServiceRequestId = request.Id;
            need.ReviewedById = ActorId;
            need.ReviewedAt = now;

            // Resident notification.
            _db.Notifications.Add(new Notification
            {
                UserId = need.Issue.ReporterId,
                IssueId = need.IssueId,
                Title = "Private service provider assigned",
                Message =
                    "An Admin assigned " +
                    provider.BusinessName +
                    " to your private service issue. " +
                    "Open My Private Issues for details.",
                NotificationType =
                    "PrivateServiceAssigned",
                CreatedAt = now
            });

            // Provider notification.
            // Do not expose the Resident's private
            // issue URL in a provider notification.
            _db.Notifications.Add(new Notification
            {
                UserId = provider.UserId,
                IssueId = null,
                Title = "New service assignment",
                Message =
                    "A new " + provider.ServiceType +
                    " request has been assigned to you. " +
                    "Open Service Requests to review it.",
                NotificationType =
                    "ProviderAssignment",
                CreatedAt = now
            });

            try
            {
                await _db.SaveChangesAsync();
                await transaction.CommitAsync();
            }
            catch (DbUpdateConcurrencyException)
            {
                return Conflict(
                    "The requirement changed. " +
                    "Reload before assigning.");
            }

            TempData["SuccessMessage"] =
                "Provider assigned successfully.";

            return RedirectToAction(
                nameof(Details), new { id });
        }

        // ======================================
        // ADMIN: THE RESIDENT SAID "NOT COMPLETE"
        // ======================================

        [HttpPost]
        [ValidateAntiForgeryToken]
        [Authorize(Roles = "Admin")]
        public async Task<IActionResult> DecideCompletion(
            int id,
            bool? complete,
            string? note,
            [FromServices] IIssueVerificationService verification)
        {
            if (!await AllowedAsync(
                PermissionCodes.ProvidersAssign))
            {
                return Forbid();
            }

            int? issueId = await _db.Set<PrivateServiceNeed>()
                .AsNoTracking()
                .Where(n => n.Id == id)
                .Select(n => (int?)n.IssueId)
                .FirstOrDefaultAsync();

            if (issueId == null)
            {
                return NotFound();
            }

            try
            {
                if (complete == null)
                {
                    throw new ValidationException(
                        "Please choose a decision.");
                }

                await verification.DecideAsync(
                    issueId.Value, ActorId, complete.Value, note);

                bool needsProvider = await _db
                    .Set<PrivateServiceNeed>()
                    .AnyAsync(n =>
                        n.Id == id &&
                        n.Status == PrivateServiceNeed.Pending);

                TempData["SuccessMessage"] = complete.Value
                    ? "Work confirmed as complete."
                    : needsProvider
                        ? "That provider is no longer available. " +
                          "Assign another provider below."
                        : "Work sent back to the same provider.";
            }
            catch (ValidationException ex)
            {
                TempData["ErrorMessage"] = ex.Message;
            }
            catch (DbUpdateConcurrencyException)
            {
                TempData["ErrorMessage"] =
                    "This request changed. Reload and try again.";
            }

            return RedirectToAction(
                nameof(Details), new { id });
        }

        // ======================================
        // ADMIN: KEEP PENDING, NOTIFY LATER
        // ======================================

        [HttpPost]
        [ValidateAntiForgeryToken]
        [Authorize(Roles = "Admin")]
        public async Task<IActionResult> KeepPending(int id)
        {
            if (!await AllowedAsync(
                PermissionCodes.ProvidersAssign))
            {
                return Forbid();
            }

            var need = await _db
                .Set<PrivateServiceNeed>()
                .Include(n => n.Issue)
                .FirstOrDefaultAsync(n => n.Id == id);

            if (need == null)
            {
                return NotFound();
            }

            if (need.Status != PrivateServiceNeed.Pending ||
                need.Issue.IsArchived)
            {
                TempData["ErrorMessage"] =
                    "Only a new request can be kept " +
                    "pending for later.";

                return RedirectToAction(
                    nameof(Details), new { id });
            }

            DateTime now = DateTime.UtcNow;

            need.Status = PrivateServiceNeed.WaitingForProvider;
            need.ReviewedById = ActorId;
            need.ReviewedAt = now;

            _db.Notifications.Add(new Notification
            {
                UserId = need.Issue.ReporterId,
                IssueId = need.IssueId,
                Title = "Your private request is pending",
                Message =
                    "No provider for " +
                    need.RequestedServiceType +
                    " is available right now. Your request " +
                    "stays open and we will notify you when " +
                    "a provider is assigned.",
                NotificationType =
                    NotificationTypes.WaitingForProvider,
                CreatedAt = now
            });

            try
            {
                await _db.SaveChangesAsync();
            }
            catch (DbUpdateConcurrencyException)
            {
                return Conflict(
                    "This requirement was modified. " +
                    "Reload before changing it.");
            }

            TempData["SuccessMessage"] =
                "Request kept pending. The resident was notified, " +
                "and you will be notified when a matching " +
                "provider becomes available.";

            return RedirectToAction(
                nameof(Details), new { id });
        }

        // ======================================
        // ADMIN: REJECT WITH REASON
        // ======================================

        [HttpPost]
        [ValidateAntiForgeryToken]
        [Authorize(Roles = "Admin")]
        public async Task<IActionResult> Reject(
            int id,
            string reason)
        {
            if (!await AllowedAsync(
                PermissionCodes.ProvidersAssign))
            {
                return Forbid();
            }

            if (id <= 0)
            {
                return NotFound();
            }

            string message = (reason ?? "").Trim();

            if (message.Length < 10 ||
                message.Length > 1000)
            {
                TempData["ErrorMessage"] =
                    "Provide a reason between " +
                    "10 and 1,000 characters.";

                return RedirectToAction(
                    nameof(Details), new { id });
            }

            var need = await _db
                .Set<PrivateServiceNeed>()
                .Include(n => n.Issue)
                .FirstOrDefaultAsync(n => n.Id == id);

            if (need == null)
            {
                return NotFound();
            }

            if (!need.IsOpen)
            {
                TempData["ErrorMessage"] =
                    "Only pending requirements " +
                    "can be rejected.";

                return RedirectToAction(
                    nameof(Details), new { id });
            }

            DateTime now = DateTime.UtcNow;

            need.Status = PrivateServiceNeed.Rejected;
            need.RejectionReason = message;
            need.ReviewedAt = now;
            need.ReviewedById = ActorId;

            _db.Notifications.Add(new Notification
            {
                UserId = need.Issue.ReporterId,
                IssueId = need.IssueId,
                Title = "Private service requirement rejected",
                Message =
                    "Your private service requirement " +
                    "was rejected. Open My Private Issues " +
                    "to read the reason.",
                NotificationType =
                    "PrivateServiceRejected",
                CreatedAt = now
            });

            try
            {
                await _db.SaveChangesAsync();
            }
            catch (DbUpdateConcurrencyException)
            {
                return Conflict(
                    "This requirement was modified. " +
                    "Reload before rejecting it.");
            }

            TempData["SuccessMessage"] =
                "Requirement rejected and reason saved.";

            return RedirectToAction(
                nameof(Details), new { id });
        }
    }
}
