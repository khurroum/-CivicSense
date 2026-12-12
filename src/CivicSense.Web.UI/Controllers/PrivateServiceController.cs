
using System;
using System.Collections.Generic;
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
        public async Task<IActionResult> MyIssues()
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

            var model = issues.Select(i =>
                new PrivateIssueSelectionViewModel
                {
                    Issue = i,
                    Need = i.PrivateServiceNeed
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
                .OrderBy(n => n.Status)
                .ThenByDescending(n => n.CreatedAt)
                .ToListAsync();

            return View(needs);
        }

        // ======================================
        // ADMIN: MATCHING PROVIDERS
        // ======================================

        [HttpGet]
        [Authorize(Roles = "Admin")]
        public async Task<IActionResult> Details(int id)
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

            return View(new PrivateServiceReviewViewModel
            {
                Need = need,
                MatchingProviders = matching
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

            if (need.Status != PrivateServiceNeed.Pending)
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

            bool existingRequest = await _db.ServiceRequests
                .AnyAsync(r =>
                    r.IssueId == need.IssueId);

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

            if (need.Status != PrivateServiceNeed.Pending)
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
