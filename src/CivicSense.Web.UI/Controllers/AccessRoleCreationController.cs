
using System;
using System.ComponentModel.DataAnnotations;
using System.Linq;
using System.Security.Claims;
using System.Threading.Tasks;
using CivicSense.Entities;
using CivicSense.Facade.DTOs;
using CivicSense.Facade.Interface;
using CivicSense.Web.UI.Security;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace CivicSense.Web.UI.Controllers
{
    [Authorize(Roles = "Admin")]
    [Authorize(Policy = PermissionCodes.ManageAccess)]
    public sealed class AccessRoleCreationController : Controller
    {
        private readonly IAccessAdminService _access;

        public AccessRoleCreationController(
            IAccessAdminService access)
        {
            _access = access;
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
        // CREATE CUSTOM ROLE
        // =========================================

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Create(
            [Bind(Prefix = "Form")] GroupAdminInputDto model,
            string? presetKey)
        {
            if (!ModelState.IsValid)
            {
                TempData["ErrorMessage"] =
                    "Enter a valid role name and description.";

                return RedirectToAction(
                    "EditRole",
                    "AccessAdmin",
                    new { id = 0 });
            }

            var preset = PermissionPresetCatalog.All
                .FirstOrDefault(x =>
                    string.Equals(
                        x.Key,
                        presetKey,
                        StringComparison.OrdinalIgnoreCase));

            if (preset == null || !preset.CanApply)
            {
                TempData["ErrorMessage"] =
                    "Select a recommended permission " +
                    "profile before creating this role.";

                return RedirectToAction(
                    "EditRole",
                    "AccessAdmin",
                    new { id = 0 });
            }

            if (preset.BaseRole != UserRoleLookup.Resident &&
                preset.BaseRole != UserRoleLookup.Staff)
            {
                return Forbid();
            }

            // The provider workflow specifically needs
            // a Resident-based Service Provider role.
            if (string.Equals(
                    model.Name?.Trim(),
                    "Service Provider",
                    StringComparison.OrdinalIgnoreCase) &&
                preset.BaseRole != UserRoleLookup.Resident)
            {
                TempData["ErrorMessage"] =
                    "The Service Provider role requires " +
                    "the Service Provider or Resident " +
                    "permission profile.";

                return RedirectToAction(
                    "EditRole",
                    "AccessAdmin",
                    new { id = 0 });
            }

            // Important:
            // Ignore any classification submitted by
            // the browser. The server determines it
            // from the selected approved preset.
            model.CustomRoleBaseId = preset.BaseRole;

            try
            {
                int newRoleId = await _access.SaveGroupAsync(
                    0,
                    model,
                    ActorId);

                TempData["SuccessMessage"] =
                    "Custom role created successfully. " +
                    "Permissions can be edited anytime.";

                return RedirectToAction(
                    "EditRole",
                    "AccessAdmin",
                    new { id = newRoleId });
            }
            catch (ValidationException ex)
            {
                TempData["ErrorMessage"] = ex.Message;
            }
            catch (DbUpdateConcurrencyException)
            {
                TempData["ErrorMessage"] =
                    "The role information changed. " +
                    "Please try again.";
            }

            return RedirectToAction(
                "EditRole",
                "AccessAdmin",
                new { id = 0 });
        }
    }
}
