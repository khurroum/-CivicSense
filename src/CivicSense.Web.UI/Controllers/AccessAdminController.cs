using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using CivicSense.Entities;
using CivicSense.Facade.DTOs;
using CivicSense.Facade.Interface;
using CivicSense.Web.UI.Security;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace CivicSense.Web.UI.Controllers
{
    [Authorize(Policy = PermissionCodes.ManageAccess)]
    public class AccessAdminController : Controller
    {
        private readonly IAccessAdminService _access;

        public AccessAdminController(IAccessAdminService access)
        {
            _access = access;
        }

        private int CurrentUserId
        {
            get
            {
                if (!int.TryParse(
                    User.FindFirstValue(ClaimTypes.NameIdentifier),
                    out int id) || id <= 0)
                {
                    throw new UnauthorizedAccessException(
                        "Invalid authentication session.");
                }

                return id;
            }
        }

        // USER DIRECTORY

        [HttpGet]
        public async Task<IActionResult> Users(string? q)
        {
            var users = await _access.GetUsersAsync(CurrentUserId);

            ViewBag.TotalUsers = users.Count;
            ViewBag.Query = q;

            if (!string.IsNullOrWhiteSpace(q))
            {
                string term = q.Trim();

                users = users.Where(x =>
                    x.FullName.Contains(
                        term, StringComparison.OrdinalIgnoreCase) ||
                    x.Email.Contains(
                        term, StringComparison.OrdinalIgnoreCase) ||
                    x.RoleName.Contains(
                        term, StringComparison.OrdinalIgnoreCase))
                    .ToList();
            }

            return View(users);
        }

        // ROLE DIRECTORY

        [HttpGet]
        public async Task<IActionResult> Roles()
        {
            var groups = await _access.GetGroupsAsync(CurrentUserId);

            ViewBag.IsRoles = true;

            return View(
                "Groups",
                groups.Where(x => x.IsRole).ToList());
        }

        // OPTIONAL PERMISSION GROUPS

        [HttpGet]
        public async Task<IActionResult> Groups()
        {
            var groups = await _access.GetGroupsAsync(CurrentUserId);

            ViewBag.IsRoles = false;

            return View(groups.Where(x => !x.IsRole).ToList());
        }

        [HttpGet]
        public async Task<IActionResult> EditRole(
            [FromRoute] int id = 0)
        {
            var page = await _access.GetGroupPageAsync(
                id, CurrentUserId);

            if (id == 0)
            {
                page.Form.CustomRoleBaseId =
                    UserRoleLookup.Staff;
            }
            else if (!page.IsRole)
            {
                return NotFound();
            }

            return View("EditGroup", page);
        }

        [HttpGet]
        public async Task<IActionResult> EditGroup(
            [FromRoute] int id = 0)
        {
            return View(await _access.GetGroupPageAsync(
                id, CurrentUserId));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> EditGroup(
            [FromRoute] int id,
            [Bind(Prefix = "Form")] GroupAdminInputDto model)
        {
            if (!ModelState.IsValid)
            {
                TempData["ErrorMessage"] =
                    "Please check the submitted information.";
            }
            else
            {
                try
                {
                    int savedId = await _access.SaveGroupAsync(
                        id, model, CurrentUserId);

                    TempData["SuccessMessage"] =
                        "Role or group saved successfully.";

                    return RedirectToAction(
                        nameof(EditGroup),
                        new { id = savedId });
                }
                catch (ValidationException ex)
                {
                    TempData["ErrorMessage"] = ex.Message;
                }
                catch (DbUpdateConcurrencyException)
                {
                    TempData["ErrorMessage"] =
                        "This record changed. Review the latest information.";
                }
            }

            string action = id == 0 &&
                model.CustomRoleBaseId.HasValue
                ? nameof(EditRole)
                : nameof(EditGroup);

            return RedirectToAction(action, new { id });
        }

        // USER ACCOUNT DETAILS

        [HttpGet]
        public async Task<IActionResult> EditUser(
            [FromRoute] int id = 0)
        {
            return View(await _access.GetUserPageAsync(
                id, CurrentUserId));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> EditUser(
            [FromRoute] int id,
            [Bind(Prefix = "Form")] UserAdminInputDto model)
        {
            // Editing account details must not accidentally
            // reset the individual's existing permissions.
            model.PreserveDirectPermissions = true;

            if (!ModelState.IsValid)
            {
                TempData["ErrorMessage"] =
                    "Check the account information and password.";
            }
            else
            {
                try
                {
                    int savedId = await _access.SaveUserAsync(
                        id, model, CurrentUserId);

                    await NotifyWaitingRequestsAsync(savedId);

                    TempData["SuccessMessage"] =
                        "User account saved successfully.";

                    return RedirectToAction(
                        nameof(EditUser),
                        new { id = savedId });
                }
                catch (ValidationException ex)
                {
                    TempData["ErrorMessage"] = ex.Message;
                }
                catch (DbUpdateConcurrencyException)
                {
                    TempData["ErrorMessage"] =
                        "This account changed. Review the latest information.";
                }
            }

            return RedirectToAction(
                nameof(EditUser), new { id });
        }

        // The new access may make this user a provider who can
        // take private requests that are waiting.
        private Task NotifyWaitingRequestsAsync(int userId)
        {
            var services = HttpContext.RequestServices;

            return services
                .GetRequiredService<AdminWorkflowNotifier>()
                .NotifyProviderAvailableAsync(
                    userId,
                    services.GetRequiredService<
                        IPermissionService>());
        }

        // DEDICATED PERMISSION CHECKLIST

        [HttpGet]
        public async Task<IActionResult> EditPermissions(
            [FromRoute] int id)
        {
            if (id <= 0)
                return NotFound();

            var page = await _access.GetUserPageAsync(
                id, CurrentUserId);

            return View(page);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> EditPermissions(
            [FromRoute] int id,
            PermissionChecklistDto model)
        {
            if (id <= 0)
                return NotFound();

            if (!ModelState.IsValid)
            {
                TempData["ErrorMessage"] =
                    "Invalid permission form. Please try again.";
            }
            else
            {
                try
                {
                    await _access.SaveChecklistAsync(
                        id, model, CurrentUserId);

                    await NotifyWaitingRequestsAsync(id);

                    TempData["SuccessMessage"] =
                        "Individual permissions updated successfully.";
                }
                catch (ValidationException ex)
                {
                    TempData["ErrorMessage"] = ex.Message;
                }
                catch (DbUpdateConcurrencyException)
                {
                    TempData["ErrorMessage"] =
                        "Permissions have changed. Review the latest checklist.";
                }
            }

            return RedirectToAction(
                nameof(EditPermissions), new { id });
        }
    }
}