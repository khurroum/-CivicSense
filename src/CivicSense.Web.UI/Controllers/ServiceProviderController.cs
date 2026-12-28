
using System;
using System.ComponentModel.DataAnnotations;
using System.Linq;
using System.Security.Claims;
using System.Threading.Tasks;
using CivicSense.DataAccess;
using CivicSense.Entities;
using CivicSense.Facade.DTOs;
using CivicSense.Facade.Interface;
using CivicSense.Web.UI.Security;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace CivicSense.Web.UI.Controllers
{
    [Authorize]
    public sealed class ServiceProviderController : Controller
    {
        private readonly ApplicationDbContext _db;
        private readonly IServiceProviderService _providers;
        private readonly IPermissionService _permissions;

        public ServiceProviderController(
            ApplicationDbContext db,
            IServiceProviderService providers,
            IPermissionService permissions)
        {
            _db = db;
            _providers = providers;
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

        private Task<bool> HasPermissionAsync(string code)
        {
            return _permissions.HasPermissionAsync(
                ActorId, code);
        }

        // ======================================
        // VERIFIED PROVIDER DIRECTORY
        // ======================================

        [HttpGet]
        public async Task<IActionResult> Index(
            string? search,
            string? serviceType)
        {
            if (!await HasPermissionAsync(
                    PermissionCodes.ProvidersView))
            {
                return Forbid();
            }

            var query = ProviderEligibility
                .Eligible(_db)
                .AsNoTracking();

            if (!string.IsNullOrWhiteSpace(search))
            {
                string term = search.Trim();

                query = query.Where(p =>
                    p.BusinessName.Contains(term) ||
                    p.ServiceArea.Contains(term) ||
                    p.ServiceType.Contains(term));
            }

            if (!string.IsNullOrWhiteSpace(serviceType))
            {
                string selected = serviceType.Trim();

                query = query.Where(p =>
                    p.ServiceType == selected);
            }

            // This also removes providers whose
            // custom role has been revoked.
            var providers = await query
                .OrderBy(p => p.ServiceType)
                .ThenBy(p => p.BusinessName)
                .ToListAsync();

            ViewBag.Search = search;
            ViewBag.ServiceType = serviceType;

            ViewBag.ServiceTypes =
                await ProviderEligibility
                    .Eligible(_db)
                    .AsNoTracking()
                    .Select(p => p.ServiceType)
                    .Distinct()
                    .OrderBy(x => x)
                    .ToListAsync();

            return View(providers);
        }

        // ======================================
        // RESIDENT: APPLY AS PROVIDER
        // ======================================

        [HttpGet]
        [Authorize(Roles = "Resident")]
        public async Task<IActionResult> Register()
        {
            if (!await HasPermissionAsync(
                    PermissionCodes.ProvidersApply))
            {
                return Forbid();
            }

            bool exists = await _db.ServiceProviders
                .AsNoTracking()
                .AnyAsync(p => p.UserId == ActorId);

            if (exists)
            {
                return RedirectToAction(nameof(MyProfile));
            }

            return View(new ServiceProviderCreateDto());
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [Authorize(Roles = "Resident")]
        public async Task<IActionResult> Register(
            ServiceProviderCreateDto model)
        {
            if (!await HasPermissionAsync(
                    PermissionCodes.ProvidersApply))
            {
                return Forbid();
            }

            if (!ModelState.IsValid)
            {
                return View(model);
            }

            try
            {
                await _providers.RegisterAsync(
                    ActorId, model);

                TempData["SuccessMessage"] =
                    "Your provider application has been " +
                    "submitted for Admin review.";

                return RedirectToAction(nameof(MyProfile));
            }
            catch (ValidationException ex)
            {
                ModelState.AddModelError(
                    string.Empty, ex.Message);
            }
            catch (UnauthorizedAccessException)
            {
                return Forbid();
            }

            return View(model);
        }

        // ======================================
        // RESIDENT: PROVIDER PROFILE
        // ======================================

        [HttpGet]
        [Authorize(Roles = "Resident")]
        public async Task<IActionResult> MyProfile()
        {
            int actorId = ActorId;

            var provider = await _db.ServiceProviders
                .AsNoTracking()
                .FirstOrDefaultAsync(p =>
                    p.UserId == actorId);

            if (provider == null)
            {
                return RedirectToAction(nameof(Register));
            }

            bool eligible =
                await ProviderEligibility.IsEligibleAsync(
                    _db, actorId);

            bool canProcess =
                await _permissions.HasPermissionAsync(
                    actorId, PermissionCodes.ServicesProcess);

            ViewBag.CanReceiveAssignments =
                eligible && canProcess;

            return View("Profile", provider);
        }

        // ======================================
        // ADMIN: APPLICATION QUEUE
        // ======================================

        [HttpGet]
        [Authorize(Roles = "Admin")]
        public async Task<IActionResult> Verify()
        {
            if (!await HasPermissionAsync(
                    PermissionCodes.ProvidersReview))
            {
                return Forbid();
            }

            var applications = await _db.ServiceProviders
                .AsNoTracking()
                .Include(p => p.User)
                .OrderBy(p => p.IsVerified)
                .ThenByDescending(p => p.CreatedAt)
                .ToListAsync();

            return View(applications);
        }

        // ======================================
        // ADMIN: TAKE ACTION
        // ======================================

        [HttpGet]
        [Authorize(Roles = "Admin")]
        public async Task<IActionResult> TakeAction(int id)
        {
            if (!await HasPermissionAsync(
                    PermissionCodes.ManageAccess))
            {
                return Forbid();
            }

            var provider = await _db.ServiceProviders
                .AsNoTracking()
                .FirstOrDefaultAsync(p => p.Id == id);

            if (provider == null)
            {
                return NotFound();
            }

            // Navigation only. No GET request
            // may silently change the user's role.
            return RedirectToAction(
                "EditUser",
                "AccessAdmin",
                new { id = provider.UserId });
        }

        // ======================================
        // ADMIN: VERIFY PROVIDER
        // ======================================

        [HttpPost]
        [ValidateAntiForgeryToken]
        [Authorize(Roles = "Admin")]
        public async Task<IActionResult> Approve(
            int id,
            [FromServices] AdminWorkflowNotifier notifier)
        {
            if (!await HasPermissionAsync(
                    PermissionCodes.ProvidersVerify))
            {
                return Forbid();
            }

            if (id <= 0)
            {
                return NotFound();
            }

            var application = await _db.ServiceProviders
                .AsNoTracking()
                .Include(p => p.User)
                .FirstOrDefaultAsync(p => p.Id == id);

            if (application == null)
            {
                return NotFound();
            }

            if (!application.IsActive ||
                !application.User.IsActive)
            {
                TempData["ErrorMessage"] =
                    "Inactive accounts or applications " +
                    "cannot be verified.";

                return RedirectToAction(nameof(Verify));
            }

            bool correctRole =
                await ProviderEligibility.HasProviderRoleAsync(
                    _db, application.UserId);

            if (!correctRole)
            {
                TempData["ErrorMessage"] =
                    "Use Take Action to assign the " +
                    "Resident-based Service Provider " +
                    "custom role before verification.";

                return RedirectToAction(nameof(Verify));
            }

            bool canProcess =
                await _permissions.HasPermissionAsync(
                    application.UserId,
                    PermissionCodes.ServicesProcess);

            if (!canProcess)
            {
                TempData["ErrorMessage"] =
                    "The applicant must also have " +
                    "Services.Process permission. " +
                    "Configure the Service Provider role " +
                    "or the applicant's access first.";

                return RedirectToAction(nameof(Verify));
            }

            try
            {
                await _providers.VerifyAsync(
                    id, ActorId);

                await notifier.NotifyProviderAvailableAsync(
                    application.UserId, _permissions);

                TempData["SuccessMessage"] =
                    "Provider verified successfully.";
            }
            catch (ValidationException ex)
            {
                TempData["ErrorMessage"] = ex.Message;
            }
            catch (UnauthorizedAccessException)
            {
                return Forbid();
            }

            return RedirectToAction(nameof(Verify));
        }

        // ======================================
        // ADMIN: ENABLE / DISABLE PROFILE
        // ======================================

        [HttpPost]
        [ValidateAntiForgeryToken]
        [Authorize(Roles = "Admin")]
        public async Task<IActionResult> SetActive(
            int id,
            bool active,
            [FromServices] AdminWorkflowNotifier notifier)
        {
            if (!await HasPermissionAsync(
                    PermissionCodes.ProvidersVerify))
            {
                return Forbid();
            }

            var provider = await _db.ServiceProviders
                .FirstOrDefaultAsync(p => p.Id == id);

            if (provider == null)
            {
                return NotFound();
            }

            if (active && provider.IsVerified)
            {
                bool correctRole =
                    await ProviderEligibility.HasProviderRoleAsync(
                        _db, provider.UserId);

                bool canProcess =
                    await _permissions.HasPermissionAsync(
                        provider.UserId,
                        PermissionCodes.ServicesProcess);

                if (!correctRole || !canProcess)
                {
                    TempData["ErrorMessage"] =
                        "The provider's role and processing " +
                        "permission must be valid before " +
                        "reactivation.";

                    return RedirectToAction(nameof(Verify));
                }
            }

            provider.IsActive = active;

            await _db.SaveChangesAsync();

            await notifier.NotifyProviderAvailableAsync(
                provider.UserId, _permissions);

            TempData["SuccessMessage"] = active
                ? "Provider profile activated."
                : "Provider profile deactivated.";

            return RedirectToAction(nameof(Verify));
        }
    }
}
