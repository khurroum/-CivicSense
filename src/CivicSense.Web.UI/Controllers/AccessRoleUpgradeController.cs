
using System;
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

namespace CivicSense.Web.UI.Controllers
{
    public sealed class RoleUpgradePage
    {
        public int UserId { get; set; }

        public string FullName { get; set; } = "";
        public string Email { get; set; } = "";

        public byte CurrentBaseRole { get; set; }

        public int CurrentRoleGroupId { get; set; }

        public string CurrentRoleName { get; set; } = "";

        public bool IsActive { get; set; }

        public System.Collections.Generic.List<PermissionGroup>
            Roles
        { get; set; } = new();
    }

    public sealed class AccountDeletionPage
    {
        public int UserId { get; set; }

        public string FullName { get; set; } = "";
        public string Email { get; set; } = "";

        public bool IsActive { get; set; }

        public bool HasOpenWork { get; set; }

        public bool HasHistory { get; set; }

        public bool CanDeletePermanently =>
            !HasOpenWork && !HasHistory;
    }

    [Authorize(Roles = "Admin")]
    [Authorize(Policy = PermissionCodes.ManageAccess)]
    public sealed class AccessRoleUpgradeController
        : Controller
    {
        private readonly ApplicationDbContext _db;
        private readonly ILogger<AccessRoleUpgradeController>
            _logger;

        public AccessRoleUpgradeController(
            ApplicationDbContext db,
            ILogger<AccessRoleUpgradeController> logger)
        {
            _db = db;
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
                        "Invalid authentication session.");
                }

                return id;
            }
        }

        private static byte? GetBaseRole(
            PermissionGroup group)
        {
            return group.DefaultRoleId ??
                   group.CustomRoleBaseId;
        }

        private static bool IsRole(
            PermissionGroup group)
        {
            return GetBaseRole(group).HasValue;
        }

        private async Task<int> GetCurrentRoleIdAsync(
            CivicSense.Entities.User user)
        {
            if (user.CustomRoleId.HasValue)
                return user.CustomRoleId.Value;

            return await _db.PermissionGroups
                .AsNoTracking()
                .Where(g =>
                    g.DefaultRoleId == user.Role)
                .Select(g => g.Id)
                .FirstOrDefaultAsync();
        }

        // =========================================
        // ROLE UPGRADE PAGE
        // =========================================

        [HttpGet]
        public async Task<IActionResult> Index(int id)
        {
            if (id <= 0)
                return NotFound();

            if (id == ActorId)
                return Forbid();

            var user = await _db.Users
                .AsNoTracking()
                .FirstOrDefaultAsync(x => x.Id == id);

            if (user == null)
                return NotFound();

            int currentRoleId =
                await GetCurrentRoleIdAsync(user);

            var roles = await _db.PermissionGroups
                .AsNoTracking()
                .Where(g =>
                    (g.DefaultRoleId.HasValue ||
                     g.CustomRoleBaseId.HasValue) &&
                    (g.IsActive ||
                     g.Id == currentRoleId))
                .OrderBy(g => g.Name)
                .ToListAsync();

            string currentName =
                roles.FirstOrDefault(g =>
                    g.Id == currentRoleId)?.Name
                ?? UserRoleLookup.NameOf(user.Role);

            var model = new RoleUpgradePage
            {
                UserId = user.Id,
                FullName = user.FullName,
                Email = user.Email,
                CurrentBaseRole = user.Role,
                CurrentRoleGroupId = currentRoleId,
                CurrentRoleName = currentName,
                IsActive = user.IsActive,
                Roles = roles
            };

            Response.Headers.CacheControl =
                "private, no-store, max-age=0";

            return View(model);
        }

        // =========================================
        // CHANGE ROLE / ACCOUNT TYPE
        // =========================================

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Change(
            int id,
            int roleGroupId,
            int currentRoleGroupId,
            string? adminConfirmation)
        {
            if (id <= 0 || roleGroupId <= 0)
                return BadRequest();

            if (id == ActorId)
                return Forbid();

            await using var transaction =
                await _db.Database.BeginTransactionAsync(
                    IsolationLevel.Serializable);

            var user = await _db.Users
                .FirstOrDefaultAsync(x => x.Id == id);

            if (user == null)
                return NotFound();

            if (!user.IsActive)
            {
                TempData["ErrorMessage"] =
                    "Activate the user account before " +
                    "changing its role.";

                return RedirectToAction(
                    nameof(Index), new { id });
            }

            int actualCurrent =
                await GetCurrentRoleIdAsync(user);

            if (actualCurrent != currentRoleGroupId)
            {
                TempData["ErrorMessage"] =
                    "The user's role changed. Reload " +
                    "the account before saving.";

                return RedirectToAction(
                    nameof(Index), new { id });
            }

            var role = await _db.PermissionGroups
                .AsNoTracking()
                .FirstOrDefaultAsync(g =>
                    g.Id == roleGroupId &&
                    g.IsActive);

            if (role == null || !IsRole(role))
            {
                TempData["ErrorMessage"] =
                    "Select a valid active role.";

                return RedirectToAction(
                    nameof(Index), new { id });
            }

            byte newBase =
                GetBaseRole(role)!.Value;

            if (!UserRoleLookup.IsDefined(newBase))
                return BadRequest();

            // Never permit an Admin-based CUSTOM role.
            // The Admin classification must always use
            // the protected built-in Admin role.
            if (newBase == UserRoleLookup.Admin &&
                role.DefaultRoleId != UserRoleLookup.Admin)
            {
                return Forbid();
            }

            // Explicit confirmation for Full Admin promotion.
            if (user.Role != UserRoleLookup.Admin &&
                newBase == UserRoleLookup.Admin &&
                adminConfirmation != "PROMOTE ADMIN")
            {
                TempData["ErrorMessage"] =
                    "To assign Full Administrator, " +
                    "type PROMOTE ADMIN in the " +
                    "confirmation field.";

                return RedirectToAction(
                    nameof(Index), new { id });
            }

            // Protect the last active full administrator.
            if (user.Role == UserRoleLookup.Admin &&
                newBase != UserRoleLookup.Admin)
            {
                int remainingAdmins = await _db.Users
                    .CountAsync(x =>
                        x.IsActive &&
                        x.Role == UserRoleLookup.Admin &&
                        x.Id != user.Id);

                if (remainingAdmins < 1)
                {
                    TempData["ErrorMessage"] =
                        "You cannot change the last " +
                        "active Full Administrator.";

                    return RedirectToAction(
                        nameof(Index), new { id });
                }
            }

            // Only real unfinished assignments block
            // incompatible account-type changes.
            // An active provider APPLICATION or PROFILE
            // alone is not active work.
            if (user.Role != newBase &&
                await HasBlockingWorkForChangeAsync(
                    user.Id, user.Role, newBase))
            {
                TempData["ErrorMessage"] =
                    "This user has unfinished assignments " +
                    "that would become inaccessible under " +
                    "the selected role. Finish or reassign " +
                    "those specific jobs first.";

                return RedirectToAction(
                    nameof(Index), new { id });
            }

            int? newCustomRoleId =
                role.CustomRoleBaseId.HasValue
                    ? role.Id
                    : null;

            bool changed =
                user.Role != newBase ||
                user.CustomRoleId != newCustomRoleId;

            if (!changed)
            {
                TempData["SuccessMessage"] =
                    "The user already has this role.";

                return RedirectToAction(
                    nameof(Index), new { id });
            }

            byte oldBase = user.Role;
            int? oldCustom = user.CustomRoleId;

            // Reset old individual grants/denials and
            // optional permission-group memberships.
            // The new role determines inherited access.
            var overrides = await _db.UserPermissions
                .Where(x => x.UserId == id)
                .ToListAsync();

            _db.UserPermissions.RemoveRange(overrides);

            user.Role = newBase;
            user.CustomRoleId = newCustomRoleId;
            user.UpdatedAt = DateTime.UtcNow;

            try
            {
                await _db.SaveChangesAsync();
                await transaction.CommitAsync();
            }
            catch (DbUpdateException)
            {
                TempData["ErrorMessage"] =
                    "The role could not be changed. " +
                    "Check the account and try again.";

                return RedirectToAction(
                    nameof(Index), new { id });
            }

            _logger.LogWarning(
                "Admin {ActorId} changed role of user {UserId} " +
                "from {OldBase}/{OldCustom} to {NewBase}/{NewCustom}.",
                ActorId, id, oldBase, oldCustom,
                newBase, newCustomRoleId);

            // A new provider may be able to take waiting requests.
            var services = HttpContext.RequestServices;

            await services
                .GetRequiredService<AdminWorkflowNotifier>()
                .NotifyProviderAvailableAsync(
                    id,
                    services.GetRequiredService<
                        IPermissionService>());

            TempData["SuccessMessage"] =
                "User role and account type updated. " +
                "The new role's permissions now apply. " +
                "The user should sign in again.";

            return RedirectToAction(
                "EditUser",
                "AccessAdmin",
                new { id });
        }

        // =========================================
        // DETECT WORK THAT WOULD BE STRANDED
        // =========================================

        private async Task<bool>
            HasBlockingWorkForChangeAsync(
                int userId,
                byte oldRole,
                byte newRole)
        {
            if (oldRole == UserRoleLookup.Staff &&
                newRole != UserRoleLookup.Staff)
            {
                bool assignedIssues =
                    await _db.IssueAssignments.AnyAsync(a =>
                        a.StaffId == userId &&
                        a.IsActive &&
                        !a.Issue.IsArchived &&
                        a.Issue.Status !=
                            IssueStatusLookup.Resolved &&
                        a.Issue.Status !=
                            IssueStatusLookup.Rejected);

                if (assignedIssues)
                    return true;
            }

            if (oldRole == UserRoleLookup.Resident &&
                newRole != UserRoleLookup.Resident)
            {
                bool unfinishedServices =
                    await _db.ServiceRequests.AnyAsync(r =>
                        (r.UserId == userId ||
                         r.ServiceProvider.UserId == userId) &&
                        (r.Status ==
                            ServiceRequestStatusLookup.Pending ||
                         r.Status ==
                            ServiceRequestStatusLookup.Accepted ||
                         r.Status ==
                            ServiceRequestStatusLookup.InProgress));

                if (unfinishedServices)
                    return true;
            }

            return false;
        }

        private Task<bool> HasAnyOpenWorkAsync(
            int id)
        {
            return HasOpenWorkCoreAsync(id);
        }

        private async Task<bool> HasOpenWorkCoreAsync(
            int id)
        {
            bool civicWork =
                await _db.IssueAssignments.AnyAsync(x =>
                    x.StaffId == id &&
                    x.IsActive &&
                    !x.Issue.IsArchived &&
                    x.Issue.Status != IssueStatusLookup.Resolved &&
                    x.Issue.Status != IssueStatusLookup.Rejected);

            if (civicWork)
                return true;

            return await _db.ServiceRequests.AnyAsync(x =>
                (x.UserId == id ||
                 x.ServiceProvider.UserId == id) &&
                (x.Status == ServiceRequestStatusLookup.Pending ||
                 x.Status == ServiceRequestStatusLookup.Accepted ||
                 x.Status ==
                    ServiceRequestStatusLookup.InProgress));
        }

        // =========================================
        // CHECK WHETHER ACCOUNT HAS HISTORY
        // =========================================

        private async Task<bool>
            HasHistoricalReferencesAsync(int id)
        {
            if (await _db.Issues.AnyAsync(x =>
                x.ReporterId == id ||
                x.ModeratedById == id))
                return true;

            if (await _db.IssueAssignments.AnyAsync(x =>
                x.StaffId == id ||
                x.AssignedById == id))
                return true;

            if (await _db.IssueStatusHistories.AnyAsync(x =>
                x.ChangedById == id))
                return true;

            if (await _db.IssueComments.AnyAsync(x =>
                x.UserId == id))
                return true;

            if (await _db.IssueConfirmations.AnyAsync(x =>
                x.UserId == id))
                return true;

            if (await _db.IssueImages.AnyAsync(x =>
                x.UploadedById == id ||
                x.WithdrawnById == id))
                return true;

            if (await _db.AIAnalyses.AnyAsync(x =>
                x.ReviewedById == id))
                return true;

            if (await _db.Feedbacks.AnyAsync(x =>
                x.UserId == id))
                return true;

            if (await _db.ServiceRequests.AnyAsync(x =>
                x.UserId == id ||
                x.ServiceProvider.UserId == id))
                return true;

            if (await _db.Set<IssueModerationAudit>()
                .AnyAsync(x => x.ChangedById == id))
                return true;

            if (await _db.Set<PrivateServiceNeed>()
                .AnyAsync(x => x.ReviewedById == id))
                return true;

            // An assigned provider must not be removed
            // from the linked private-service record.
            int? providerId = await _db.ServiceProviders
                .Where(x => x.UserId == id)
                .Select(x => (int?)x.Id)
                .FirstOrDefaultAsync();

            if (providerId.HasValue &&
                await _db.Set<PrivateServiceNeed>()
                    .AnyAsync(x =>
                        x.AssignedProviderId ==
                            providerId.Value))
                return true;

            return false;
        }

        // =========================================
        // ADMIN: ACCOUNT DELETION SCREEN
        // =========================================

        [HttpGet]
        public async Task<IActionResult> Delete(int id)
        {
            if (id <= 0)
                return NotFound();

            if (id == ActorId)
                return Forbid();

            var user = await _db.Users
                .AsNoTracking()
                .FirstOrDefaultAsync(x => x.Id == id);

            if (user == null)
                return NotFound();

            var model = new AccountDeletionPage
            {
                UserId = user.Id,
                FullName = user.FullName,
                Email = user.Email,
                IsActive = user.IsActive,
                HasOpenWork =
                    await HasAnyOpenWorkAsync(id),
                HasHistory =
                    await HasHistoricalReferencesAsync(id)
            };

            Response.Headers.CacheControl =
                "private, no-store, max-age=0";

            return View(model);
        }

        // =========================================
        // ADMIN: DEACTIVATE OR PERMANENTLY DELETE
        // =========================================

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Delete(
            int id,
            string confirmationEmail,
            string operation)
        {
            if (id <= 0)
                return NotFound();

            if (id == ActorId)
                return Forbid();

            if (operation != "deactivate" &&
                operation != "permanent")
            {
                return BadRequest();
            }

            await using var transaction =
                await _db.Database.BeginTransactionAsync(
                    IsolationLevel.Serializable);

            var user = await _db.Users
                .FirstOrDefaultAsync(x => x.Id == id);

            if (user == null)
                return NotFound();

            if (!string.Equals(
                confirmationEmail?.Trim(),
                user.Email,
                StringComparison.OrdinalIgnoreCase))
            {
                TempData["ErrorMessage"] =
                    "Enter the account's exact email " +
                    "address to confirm the action.";

                return RedirectToAction(
                    nameof(Delete), new { id });
            }

            // Never disable or delete the last Admin.
            if (user.Role == UserRoleLookup.Admin)
            {
                int others = await _db.Users.CountAsync(x =>
                    x.Id != id &&
                    x.IsActive &&
                    x.Role == UserRoleLookup.Admin);

                if (others == 0)
                {
                    TempData["ErrorMessage"] =
                        "The last active Full Administrator " +
                        "cannot be removed.";

                    return RedirectToAction(
                        nameof(Delete), new { id });
                }
            }

            if (await HasAnyOpenWorkAsync(id))
            {
                TempData["ErrorMessage"] =
                    "This account has unfinished assigned " +
                    "work or service requests. Complete " +
                    "or reassign them first.";

                return RedirectToAction(
                    nameof(Delete), new { id });
            }

            if (operation == "deactivate")
            {
                user.IsActive = false;
                user.UpdatedAt = DateTime.UtcNow;

                await _db.SaveChangesAsync();
                await transaction.CommitAsync();

                _logger.LogWarning(
                    "Admin {ActorId} deactivated user {UserId}.",
                    ActorId, id);

                TempData["SuccessMessage"] =
                    "Account deactivated. The user can " +
                    "no longer sign in. Historical data " +
                    "has been preserved.";

                return RedirectToAction(
                    "Users", "AccessAdmin");
            }

            if (await HasHistoricalReferencesAsync(id))
            {
                TempData["ErrorMessage"] =
                    "Permanent deletion is unavailable " +
                    "because this account is linked to " +
                    "issue history, assignments, comments, " +
                    "service records or audit data. " +
                    "Use Deactivate Account instead.";

                return RedirectToAction(
                    nameof(Delete), new { id });
            }

            // Remove user-specific notifications
            // and permission overrides.
            var notifications =
                await _db.Notifications
                    .Where(x => x.UserId == id)
                    .ToListAsync();

            var permissions =
                await _db.UserPermissions
                    .Where(x => x.UserId == id)
                    .ToListAsync();

            _db.Notifications.RemoveRange(notifications);
            _db.UserPermissions.RemoveRange(permissions);

            // A provider APPLICATION without assigned
            // service history may also be removed.
            var unusedProviders =
                await _db.ServiceProviders
                    .Where(x => x.UserId == id)
                    .ToListAsync();

            _db.ServiceProviders.RemoveRange(
                unusedProviders);

            _db.Users.Remove(user);

            try
            {
                await _db.SaveChangesAsync();
                await transaction.CommitAsync();
            }
            catch (DbUpdateException ex)
            {
                _logger.LogWarning(
                    ex,
                    "Permanent deletion blocked for user {UserId}.",
                    id);

                TempData["ErrorMessage"] =
                    "The database still references this " +
                    "account. Nothing was permanently " +
                    "deleted. Use Deactivate Account " +
                    "or review its linked records.";

                return RedirectToAction(
                    nameof(Delete), new { id });
            }

            _logger.LogWarning(
                "Admin {ActorId} permanently deleted user {UserId}.",
                ActorId, id);

            TempData["SuccessMessage"] =
                "Unused account permanently deleted.";

            return RedirectToAction(
                "Users", "AccessAdmin");
        }
    }
}
