
using System;
using System.Data;
using System.Security.Claims;
using System.Threading.Tasks;
using CivicSense.DataAccess;
using CivicSense.Entities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace CivicSense.Web.UI.Controllers
{
    public sealed class CustomRoleDeletePage
    {
        public int Id { get; set; }

        public string Name { get; set; }
            = string.Empty;

        public string? Description { get; set; }

        public int AssignedUsers { get; set; }

        public int PermissionReferences { get; set; }

        public bool CanDelete =>
            AssignedUsers == 0 &&
            PermissionReferences == 0;
    }

    [Authorize(Roles = "Admin")]
    [Authorize(Policy = PermissionCodes.ManageAccess)]
    public sealed class AccessRoleManagementController
        : Controller
    {
        private readonly ApplicationDbContext _db;

        private readonly ILogger<AccessRoleManagementController>
            _logger;

        public AccessRoleManagementController(
            ApplicationDbContext db,
            ILogger<AccessRoleManagementController> logger)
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
                        "Invalid administrator session.");
                }

                return id;
            }
        }

        // =========================================
        // DISPLAY DELETE CONFIRMATION
        // =========================================

        [HttpGet]
        public async Task<IActionResult> Delete(int id)
        {
            if (id <= 0)
                return NotFound();

            var role = await _db.PermissionGroups
                .AsNoTracking()
                .FirstOrDefaultAsync(x => x.Id == id);

            if (role == null)
                return NotFound();

            // Built-in roles are never deletable.
            if (role.DefaultRoleId.HasValue ||
                !role.CustomRoleBaseId.HasValue)
            {
                return Forbid();
            }

            int users = await _db.Users.CountAsync(x =>
                x.CustomRoleId == id);

            int references =
                await _db.UserPermissions.CountAsync(x =>
                    x.PermissionGroupId == id);

            var page = new CustomRoleDeletePage
            {
                Id = role.Id,
                Name = role.Name,
                Description = role.Tag,
                AssignedUsers = users,
                PermissionReferences = references
            };

            Response.Headers.CacheControl =
                "private, no-store, max-age=0";

            return View(page);
        }

        // =========================================
        // PERMANENTLY DELETE AN UNUSED CUSTOM ROLE
        // =========================================

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Delete(
            int id,
            string? confirmationName)
        {
            if (id <= 0)
                return NotFound();

            await using var transaction =
                await _db.Database.BeginTransactionAsync(
                    IsolationLevel.Serializable);

            var role = await _db.PermissionGroups
                .FirstOrDefaultAsync(x => x.Id == id);

            if (role == null)
                return NotFound();

            if (role.DefaultRoleId.HasValue ||
                !role.CustomRoleBaseId.HasValue)
            {
                return Forbid();
            }

            // Require the exact role name.
            if (!string.Equals(
                role.Name,
                confirmationName?.Trim(),
                StringComparison.Ordinal))
            {
                TempData["ErrorMessage"] =
                    "Enter the exact role name to confirm deletion.";

                return RedirectToAction(
                    nameof(Delete),
                    new { id });
            }

            // Count active AND inactive users.
            // An inactive user's role must not be
            // silently removed either.
            bool assigned = await _db.Users.AnyAsync(x =>
                x.CustomRoleId == id);

            if (assigned)
            {
                TempData["ErrorMessage"] =
                    "This role is assigned to one or more " +
                    "users. Change those users' roles first.";

                return RedirectToAction(
                    nameof(Delete),
                    new { id });
            }

            // Also protect direct references from
            // user-permission group assignments.
            bool referenced =
                await _db.UserPermissions.AnyAsync(x =>
                    x.PermissionGroupId == id);

            if (referenced)
            {
                TempData["ErrorMessage"] =
                    "This role still has user-permission " +
                    "references. Remove them before deletion.";

                return RedirectToAction(
                    nameof(Delete),
                    new { id });
            }

            // Remove role-to-permission mappings first.
            // SQL Server uses NoAction foreign keys.
            var mappings = await _db.PermissionGroupMaps
                .Where(x => x.PermissionGroupId == id)
                .ToListAsync();

            _db.PermissionGroupMaps.RemoveRange(mappings);
            _db.PermissionGroups.Remove(role);

            try
            {
                await _db.SaveChangesAsync();
                await transaction.CommitAsync();
            }
            catch (DbUpdateException ex)
            {
                _logger.LogWarning(
                    ex,
                    "Deletion blocked for custom role {RoleId}.",
                    id);

                TempData["ErrorMessage"] =
                    "This role still has database references. " +
                    "It was not deleted.";

                return RedirectToAction(
                    nameof(Delete),
                    new { id });
            }

            _logger.LogWarning(
                "Administrator {ActorId} deleted custom " +
                "role {RoleId} ({RoleName}).",
                ActorId,
                id,
                role.Name);

            TempData["SuccessMessage"] =
                "Custom role deleted successfully.";

            return RedirectToAction(
                "Roles",
                "AccessAdmin");
        }
    }
}
