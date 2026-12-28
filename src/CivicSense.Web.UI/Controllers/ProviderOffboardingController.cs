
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
using CivicSense.Web.UI.Security;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace CivicSense.Web.UI.Controllers
{
    public sealed class ProviderOffboardingListItem
    {
        public int Id { get; set; }
        public string BusinessName { get; set; } = "";
        public string ServiceType { get; set; } = "";
        public bool IsVerified { get; set; }
        public bool IsActive { get; set; }
        public int PendingCount { get; set; }
        public int ActiveWorkCount { get; set; }
    }

    public sealed class ProviderReplacementOption
    {
        public int Id { get; set; }
        public string BusinessName { get; set; } = "";
        public string ServiceArea { get; set; } = "";
        public string ServiceType { get; set; } = "";
        public int ActiveJobs { get; set; }
    }

    public sealed class ProviderOffboardingRequestItem
    {
        public int Id { get; set; }
        public int? IssueId { get; set; }
        public byte Status { get; set; }
        public string RequestedType { get; set; } = "";
        public string Description { get; set; } = "";
        public byte[] RowVersion { get; set; }
            = Array.Empty<byte>();

        public bool CanTransfer { get; set; }
        public string? BlockReason { get; set; }

        public List<ProviderReplacementOption> Candidates
        { get; set; } = new();
    }

    public sealed class ProviderOffboardingPage
    {
        public CivicSense.Entities.ServiceProvider Provider { get; set; } = null!;

        public bool CanAssign { get; set; }
        public bool CanDeactivate { get; set; }
        public bool HasOrphanedAssignment { get; set; }

        public List<ProviderOffboardingRequestItem> Requests
        { get; set; } = new();

        public List<ProviderOffboardingAudit> Audit
        { get; set; } = new();

        public bool HasOpenWork => Requests.Count > 0;
    }

    [Authorize(Roles = "Admin")]
    public sealed class ProviderOffboardingController : Controller
    {
        private readonly ApplicationDbContext _db;
        private readonly IPermissionService _permissions;
        private readonly ILogger<ProviderOffboardingController>
            _logger;

        public ProviderOffboardingController(
            ApplicationDbContext db,
            IPermissionService permissions,
            ILogger<ProviderOffboardingController> logger)
        {
            _db = db;
            _permissions = permissions;
            _logger = logger;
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
                        "Invalid administrator session.");
                }

                return id;
            }
        }

        private Task<bool> CanAssignAsync()
        {
            return _permissions.HasPermissionAsync(
                ActorId,
                PermissionCodes.ProvidersAssign);
        }

        private Task<bool> CanDeactivateAsync()
        {
            return _permissions.HasPermissionAsync(
                ActorId,
                PermissionCodes.ProvidersVerify);
        }

        private async Task<bool> CanOpenAsync()
        {
            return await CanAssignAsync() ||
                   await CanDeactivateAsync();
        }

        private static bool IsOpen(byte status)
        {
            return status ==
                ServiceRequestStatusLookup.Pending ||
                status ==
                ServiceRequestStatusLookup.Accepted ||
                status ==
                ServiceRequestStatusLookup.InProgress;
        }

        private static string? ValidateReason(
            string? reason)
        {
            reason = reason?.Trim();

            if (string.IsNullOrWhiteSpace(reason) ||
                reason.Length < 10 ||
                reason.Length > 1000)
            {
                return null;
            }

            return reason;
        }

        private IActionResult GoBack(int id, string error)
        {
            TempData["ErrorMessage"] = error;

            return RedirectToAction(
                nameof(Details),
                new { id });
        }

        private void Notify(
            int recipientId,
            int? issueId,
            string title,
            string message,
            string type,
            DateTime now)
        {
            _db.Notifications.Add(new Notification
            {
                UserId = recipientId,
                IssueId = issueId,
                Title = title,
                Message = message,
                NotificationType = type,
                IsRead = false,
                CreatedAt = now
            });
        }

        private void Record(
            int providerId,
            int? replacementId,
            int? requestId,
            string action,
            string reason,
            DateTime now)
        {
            _db.Set<ProviderOffboardingAudit>().Add(
                new ProviderOffboardingAudit
                {
                    PreviousProviderId = providerId,
                    NewProviderId = replacementId,
                    ServiceRequestId = requestId,
                    PerformedByUserId = ActorId,
                    Action = action,
                    Reason = reason,
                    CreatedAt = now
                });
        }

        // =======================================
        // ADMIN: ALL PROVIDERS
        // =======================================

        [HttpGet]
        public async Task<IActionResult> Index()
        {
            if (!await CanOpenAsync())
                return Forbid();

            var providers = await _db.ServiceProviders
                .AsNoTracking()
                .OrderByDescending(x => x.IsActive)
                .ThenBy(x => x.BusinessName)
                .Select(x => new ProviderOffboardingListItem
                {
                    Id = x.Id,
                    BusinessName = x.BusinessName,
                    ServiceType = x.ServiceType,
                    IsVerified = x.IsVerified,
                    IsActive = x.IsActive,

                    PendingCount =
                        _db.ServiceRequests.Count(r =>
                            r.ServiceProviderId == x.Id &&
                            r.Status ==
                                ServiceRequestStatusLookup.Pending),

                    ActiveWorkCount =
                        _db.ServiceRequests.Count(r =>
                            r.ServiceProviderId == x.Id &&
                            (
                                r.Status ==
                                    ServiceRequestStatusLookup.Accepted ||
                                r.Status ==
                                    ServiceRequestStatusLookup.InProgress
                            ))
                })
                .ToListAsync();

            Response.Headers.CacheControl =
                "private, no-store, max-age=0";

            return View(providers);
        }

        // =======================================
        // ADMIN: OFFBOARDING DETAILS
        // =======================================

        [HttpGet]
        public async Task<IActionResult> Details(int id)
        {
            if (!await CanOpenAsync())
                return Forbid();

            var provider = await _db.ServiceProviders
                .AsNoTracking()
                .Include(x => x.User)
                .FirstOrDefaultAsync(x => x.Id == id);

            if (provider == null)
                return NotFound();

            var requests = await _db.ServiceRequests
                .AsNoTracking()
                .Where(x =>
                    x.ServiceProviderId == id &&
                    (
                        x.Status ==
                            ServiceRequestStatusLookup.Pending ||
                        x.Status ==
                            ServiceRequestStatusLookup.Accepted ||
                        x.Status ==
                            ServiceRequestStatusLookup.InProgress
                    ))
                .OrderBy(x => x.CreatedAt)
                .ToListAsync();

            var ids = requests
                .Select(x => x.Id)
                .ToList();

            var needs = await _db.Set<PrivateServiceNeed>()
                .AsNoTracking()
                .Where(x =>
                    x.ServiceRequestId.HasValue &&
                    ids.Contains(x.ServiceRequestId.Value))
                .ToListAsync();

            var quoteIds = await _db.Set<ServiceQuotation>()
                .AsNoTracking()
                .Where(x => ids.Contains(x.ServiceRequestId))
                .Select(x => x.ServiceRequestId)
                .ToListAsync();

            var paymentIds = await _db.PaymentTransactions
                .AsNoTracking()
                .Where(x => ids.Contains(x.ServiceRequestId))
                .Select(x => x.ServiceRequestId)
                .Distinct()
                .ToListAsync();

            var quoted = quoteIds.ToHashSet();
            var paidOrAttempted = paymentIds.ToHashSet();

            var candidates = await ProviderEligibility
                .Eligible(_db)
                .AsNoTracking()
                .Where(x => x.Id != id)
                .OrderBy(x => x.BusinessName)
                .Select(x => new ProviderReplacementOption
                {
                    Id = x.Id,
                    BusinessName = x.BusinessName,
                    ServiceArea = x.ServiceArea,
                    ServiceType = x.ServiceType,
                    ActiveJobs = _db.ServiceRequests.Count(r =>
                        r.ServiceProviderId == x.Id &&
                        (r.Status ==
                            ServiceRequestStatusLookup.Pending ||
                         r.Status ==
                            ServiceRequestStatusLookup.Accepted ||
                         r.Status ==
                            ServiceRequestStatusLookup.InProgress))
                })
                .ToListAsync();

            var rows = new List<ProviderOffboardingRequestItem>();

            foreach (var request in requests)
            {
                var need = needs.FirstOrDefault(x =>
                    x.ServiceRequestId == request.Id &&
                    x.IssueId == request.IssueId &&
                    x.AssignedProviderId == id &&
                    x.Status == PrivateServiceNeed.Assigned);

                bool hasQuotation = quoted.Contains(request.Id);
                bool hasPayment = paidOrAttempted.Contains(
                    request.Id);

                bool pending =
                    request.Status ==
                        ServiceRequestStatusLookup.Pending;

                bool canTransfer =
                    pending &&
                    need != null &&
                    !hasQuotation &&
                    !hasPayment;

                string? blocked = null;

                if (!pending)
                {
                    blocked =
                        "Work was accepted or started. " +
                        "Resolve this assignment before deactivation.";
                }
                else if (hasQuotation || hasPayment)
                {
                    blocked =
                        "A quotation or payment record exists. " +
                        "Manual review is required.";
                }
                else if (need == null)
                {
                    blocked =
                        "The matching private-service assignment " +
                        "could not be verified.";
                }

                string requestedType =
                    need?.RequestedServiceType ??
                    provider.ServiceType;

                var matching = canTransfer
                    ? candidates
                        .Where(x =>
                            !string.IsNullOrWhiteSpace(
                                x.ServiceType) &&
                            string.Equals(
                                x.ServiceType.Trim(),
                                requestedType.Trim(),
                                StringComparison.OrdinalIgnoreCase) &&
                            x.Id != id)
                        .ToList()
                    : new List<ProviderReplacementOption>();

                rows.Add(new ProviderOffboardingRequestItem
                {
                    Id = request.Id,
                    IssueId = request.IssueId,
                    Status = request.Status,
                    RequestedType = requestedType,
                    Description = request.Description,
                    RowVersion = request.RowVersion,
                    CanTransfer = canTransfer,
                    BlockReason = blocked,
                    Candidates = matching
                });
            }

            bool orphaned = await _db.Set<PrivateServiceNeed>()
                .AsNoTracking()
                .AnyAsync(x =>
                    x.AssignedProviderId == id &&
                    x.Status == PrivateServiceNeed.Assigned &&
                    (
                        !x.ServiceRequestId.HasValue ||
                        !_db.ServiceRequests.Any(r =>
                            r.Id == x.ServiceRequestId.Value)
                    ));

            var audit = await _db
                .Set<ProviderOffboardingAudit>()
                .AsNoTracking()
                .Where(x =>
                    x.PreviousProviderId == id ||
                    x.NewProviderId == id)
                .OrderByDescending(x => x.CreatedAt)
                .Take(50)
                .ToListAsync();

            var model = new ProviderOffboardingPage
            {
                Provider = provider,
                CanAssign = await CanAssignAsync(),
                CanDeactivate = await CanDeactivateAsync(),
                HasOrphanedAssignment = orphaned,
                Requests = rows,
                Audit = audit
            };

            Response.Headers.CacheControl =
                "private, no-store, max-age=0";

            return View(model);
        }

        // =======================================
        // SHARED PENDING REQUEST CHECKS
        // =======================================

        private async Task<
            (ServiceRequest? Request, PrivateServiceNeed? Need,
             string? Error)> LoadTransferAsync(
            int providerId,
            int requestId,
            string? rowVersion)
        {
            var request = await _db.ServiceRequests
                .FirstOrDefaultAsync(x =>
                    x.Id == requestId &&
                    x.ServiceProviderId == providerId);

            if (request == null)
            {
                return (null, null,
                    "The assigned request was not found.");
            }

            if (request.Status !=
                ServiceRequestStatusLookup.Pending)
            {
                return (null, null,
                    "Only pending requests can be transferred.");
            }

            byte[] expected;

            try
            {
                expected = Convert.FromBase64String(
                    rowVersion ?? "");
            }
            catch (FormatException)
            {
                return (null, null,
                    "Invalid request version. Reload this page.");
            }

            if (expected.Length != 8 ||
                request.RowVersion == null ||
                !request.RowVersion.SequenceEqual(expected))
            {
                return (null, null,
                    "This request changed. Reload before proceeding.");
            }

            var hasQuotation = await _db
                .Set<ServiceQuotation>()
                .AnyAsync(x => x.ServiceRequestId == requestId);

            var hasPayment = await _db.PaymentTransactions
                .AnyAsync(x => x.ServiceRequestId == requestId);

            if (hasQuotation || hasPayment)
            {
                return (null, null,
                    "A quotation or payment record exists. " +
                    "This request requires manual resolution.");
            }

            if (!request.IssueId.HasValue)
            {
                return (null, null,
                    "Only assigned private-issue requests " +
                    "can use this workflow.");
            }

            var need = await _db.Set<PrivateServiceNeed>()
                .FirstOrDefaultAsync(x =>
                    x.ServiceRequestId == requestId &&
                    x.IssueId == request.IssueId.Value &&
                    x.AssignedProviderId == providerId &&
                    x.Status == PrivateServiceNeed.Assigned);

            if (need == null)
            {
                return (null, null,
                    "The linked private-service assignment " +
                    "is missing or has changed.");
            }

            bool ownedPrivateIssue = await _db.Issues
                .AsNoTracking()
                .AnyAsync(x =>
                    x.Id == request.IssueId.Value &&
                    x.ReporterId == request.UserId &&
                    !x.IsArchived &&
                    x.IssueType ==
                        IssueTypeLookup.PersonalPrivate);

            if (!ownedPrivateIssue)
            {
                return (null, null,
                    "The linked private issue is not valid.");
            }

            _db.Entry(request)
                .Property(x => x.RowVersion)
                .OriginalValue = expected;

            return (request, need, null);
        }

        // =======================================
        // REASSIGN AN UNTOUCHED PENDING REQUEST
        // =======================================

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Reassign(
            int id,
            int requestId,
            int targetProviderId,
            string? rowVersion,
            string? reason)
        {
            if (!await CanAssignAsync())
                return Forbid();

            string? explanation = ValidateReason(reason);

            if (explanation == null)
            {
                return GoBack(id,
                    "Enter an explanation of 10 to " +
                    "1,000 characters.");
            }

            if (targetProviderId <= 0 ||
                targetProviderId == id)
            {
                return GoBack(id,
                    "Choose another eligible provider.");
            }

            await using var transaction =
                await _db.Database.BeginTransactionAsync(
                    IsolationLevel.Serializable);

            var (request, need, error) =
                await LoadTransferAsync(
                    id, requestId, rowVersion);

            if (error != null || request == null || need == null)
                return GoBack(id, error ?? "Request unavailable.");

            var replacement = await _db.ServiceProviders
                .AsNoTracking()
                .FirstOrDefaultAsync(x =>
                    x.Id == targetProviderId);

            bool eligible = await ProviderEligibility
                .IsEligibleProviderAsync(
                    _db, targetProviderId);

            if (replacement == null ||
                !eligible ||
                replacement.UserId == request.UserId ||
                !string.Equals(
                    replacement.ServiceType.Trim(),
                    need.RequestedServiceType.Trim(),
                    StringComparison.OrdinalIgnoreCase))
            {
                return GoBack(id,
                    "The replacement provider is not " +
                    "eligible for this service category.");
            }

            int oldProviderUserId = await _db.ServiceProviders
                .Where(x => x.Id == id)
                .Select(x => x.UserId)
                .SingleAsync();

            DateTime now = DateTime.UtcNow;

            request.ServiceProviderId = replacement.Id;
            request.EstimatedCost = null;
            request.ScheduledAt = null;
            request.UpdatedAt = now;

            need.AssignedProviderId = replacement.Id;
            need.ReviewedById = ActorId;
            need.ReviewedAt = now;

            Record(
                id, replacement.Id, request.Id,
                "Reassigned", explanation, now);

            Notify(
                request.UserId,
                request.IssueId,
                "Your service provider changed",
                "Admin reassigned your private-service " +
                "request to a new eligible provider. " +
                "Open My Private Issues for the updated assignment.",
                "PrivateServiceAssigned",
                now);

            Notify(
                replacement.UserId,
                null,
                "New service assignment",
                $"A private-service request #{request.Id} " +
                "has been assigned to you.",
                "ProviderAssignment",
                now);

            Notify(
                oldProviderUserId,
                null,
                "Service assignment transferred",
                $"Your pending request #{request.Id} " +
                "was transferred to another provider. " +
                "Reason: " + explanation,
                "ProviderAssignment",
                now);

            try
            {
                await _db.SaveChangesAsync();
                await transaction.CommitAsync();
            }
            catch (DbUpdateConcurrencyException)
            {
                return GoBack(id,
                    "The request changed during reassignment. " +
                    "Reload and try again.");
            }
            catch (DbUpdateException)
            {
                return GoBack(id,
                    "Reassignment could not be saved. " +
                    "No provider change was committed.");
            }

            _logger.LogWarning(
                "Admin {ActorId} reassigned request {RequestId} " +
                "from provider {OldId} to provider {NewId}.",
                ActorId, request.Id, id, replacement.Id);

            TempData["SuccessMessage"] =
                "Request reassigned. Both providers " +
                "and the Resident were notified.";

            return RedirectToAction(
                nameof(Details), new { id });
        }

        // =======================================
        // RETURN PENDING REQUEST TO ADMIN QUEUE
        // =======================================

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ReturnToQueue(
            int id,
            int requestId,
            string? rowVersion,
            string? reason)
        {
            if (!await CanAssignAsync())
                return Forbid();

            string? explanation = ValidateReason(reason);

            if (explanation == null)
            {
                return GoBack(id,
                    "Enter an explanation of 10 to " +
                    "1,000 characters.");
            }

            await using var transaction =
                await _db.Database.BeginTransactionAsync(
                    IsolationLevel.Serializable);

            var (request, need, error) =
                await LoadTransferAsync(
                    id, requestId, rowVersion);

            if (error != null || request == null || need == null)
                return GoBack(id, error ?? "Request unavailable.");

            int formerProviderUserId =
                await _db.ServiceProviders
                    .Where(x => x.Id == id)
                    .Select(x => x.UserId)
                    .SingleAsync();

            DateTime now = DateTime.UtcNow;

            // Keep the historical request, but mark it
            // cancelled so it is no longer active.
            request.Status =
                ServiceRequestStatusLookup.Cancelled;

            request.UpdatedAt = now;

            // Put the private need back in Admin's
            // unassigned queue without deleting it.
            need.Status = PrivateServiceNeed.Pending;
            need.AssignedProviderId = null;
            need.ServiceRequestId = null;
            need.ReviewedById = ActorId;
            need.ReviewedAt = now;

            Record(
                id, null, request.Id,
                "ReturnedToQueue", explanation, now);

            Notify(
                request.UserId,
                request.IssueId,
                "Provider assignment reopened",
                "Your previous provider assignment was " +
                "withdrawn. Admin is reviewing the request " +
                "for another provider. Reason: " + explanation,
                "PrivateServiceAssigned",
                now);

            Notify(
                formerProviderUserId,
                null,
                "Pending assignment withdrawn",
                $"Request #{request.Id} was withdrawn " +
                "from your assigned work.",
                "ProviderAssignment",
                now);

            var adminIds = await _db.Users
                .AsNoTracking()
                .Where(x =>
                    x.IsActive &&
                    x.Role == UserRoleLookup.Admin)
                .Select(x => x.Id)
                .ToListAsync();

            foreach (int adminId in adminIds)
            {
                Notify(
                    adminId,
                    request.IssueId,
                    "Private issue needs reassignment",
                    $"Issue #{request.IssueId} was returned " +
                    "to the assignment queue after provider " +
                    "offboarding.",
                    "PrivateServiceNeedsAdminReview",
                    now);
            }

            try
            {
                await _db.SaveChangesAsync();
                await transaction.CommitAsync();
            }
            catch (DbUpdateConcurrencyException)
            {
                return GoBack(id,
                    "The request changed. Reload and retry.");
            }
            catch (DbUpdateException)
            {
                return GoBack(id,
                    "Unable to return the request " +
                    "to the assignment queue.");
            }

            _logger.LogWarning(
                "Admin {ActorId} returned request {RequestId} " +
                "to private-service review.",
                ActorId, request.Id);

            TempData["SuccessMessage"] =
                "Request returned to Admin review. " +
                "The Resident and provider were notified.";

            return RedirectToAction(
                nameof(Details), new { id });
        }

        // =======================================
        // DEACTIVATE VERIFIED PROVIDER
        // =======================================

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Deactivate(
            int id,
            string? reason)
        {
            if (!await CanDeactivateAsync())
                return Forbid();

            string? explanation = ValidateReason(reason);

            if (explanation == null)
            {
                return GoBack(id,
                    "Enter a deactivation reason containing " +
                    "10 to 1,000 characters.");
            }

            await using var transaction =
                await _db.Database.BeginTransactionAsync(
                    IsolationLevel.Serializable);

            var provider = await _db.ServiceProviders
                .FirstOrDefaultAsync(x => x.Id == id);

            if (provider == null)
                return NotFound();

            if (!provider.IsVerified)
            {
                return GoBack(id,
                    "Unverified applications must be handled " +
                    "through Provider Application Review.");
            }

            if (!provider.IsActive)
            {
                TempData["SuccessMessage"] =
                    "This provider is already inactive.";

                return RedirectToAction(
                    nameof(Details), new { id });
            }

            bool unfinished = await _db.ServiceRequests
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

            if (unfinished)
            {
                return GoBack(id,
                    "This provider still has pending, accepted " +
                    "or in-progress requests. Resolve them first.");
            }

            bool orphaned = await _db.Set<PrivateServiceNeed>()
                .AnyAsync(x =>
                    x.AssignedProviderId == id &&
                    x.Status == PrivateServiceNeed.Assigned &&
                    (
                        !x.ServiceRequestId.HasValue ||
                        !_db.ServiceRequests.Any(r =>
                            r.Id == x.ServiceRequestId.Value)
                    ));

            if (orphaned)
            {
                return GoBack(id,
                    "An inconsistent private-service assignment " +
                    "was detected. Review it before deactivation.");
            }

            DateTime now = DateTime.UtcNow;

            // Historical verification is retained.
            // Inactive providers are excluded by
            // ProviderEligibility.Eligible(_db).
            provider.IsActive = false;

            Record(
                id, null, null,
                "Deactivated", explanation, now);

            Notify(
                provider.UserId,
                null,
                "Service provider profile deactivated",
                "Admin has deactivated your provider profile. " +
                "You will not receive new assignments. " +
                "Reason: " + explanation,
                "ProviderAccountDeactivated",
                now);

            try
            {
                await _db.SaveChangesAsync();
                await transaction.CommitAsync();
            }
            catch (DbUpdateConcurrencyException)
            {
                return GoBack(id,
                    "The provider record changed. Try again.");
            }
            catch (DbUpdateException)
            {
                return GoBack(id,
                    "The provider could not be deactivated.");
            }

            _logger.LogWarning(
                "Admin {ActorId} deactivated provider {ProviderId}.",
                ActorId, id);

            TempData["SuccessMessage"] =
                "Provider deactivated. Completed work " +
                "and historical records were preserved.";

            return RedirectToAction(
                nameof(Details), new { id });
        }
    }
}
