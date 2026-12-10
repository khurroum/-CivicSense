
using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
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

namespace CivicSense.Web.UI.Controllers;

[Authorize]
public sealed class ServiceProviderController : Controller
{
    private readonly ApplicationDbContext _db;
    private readonly IServiceProviderService _providers;

    public ServiceProviderController(
        ApplicationDbContext db,
        IServiceProviderService providers)
    {
        _db = db;
        _providers = providers;
    }

    private int ActorId
    {
        get
        {
            var value = User.FindFirstValue(
                ClaimTypes.NameIdentifier);

            if (!int.TryParse(value, out int id) || id <= 0)
                throw new UnauthorizedAccessException(
                    "Invalid authentication session.");

            return id;
        }
    }

    // Directory of active, Admin-verified providers.
    [HttpGet]
    public async Task<IActionResult> Index(
        string? search,
        string? serviceType)
    {
        var query = _db.ServiceProviders
            .AsNoTracking()
            .Where(x => x.IsActive && x.IsVerified);

        if (!string.IsNullOrWhiteSpace(search))
        {
            string term = search.Trim();

            query = query.Where(x =>
                x.BusinessName.Contains(term) ||
                x.ServiceArea.Contains(term) ||
                x.ServiceType.Contains(term));
        }

        if (!string.IsNullOrWhiteSpace(serviceType))
        {
            query = query.Where(x =>
                x.ServiceType == serviceType);
        }

        var providers = await query
            .OrderBy(x => x.BusinessName)
            .ToListAsync();

        ViewBag.Search = search;
        ViewBag.ServiceType = serviceType;

        ViewBag.ServiceTypes =
            await _db.ServiceProviders
                .AsNoTracking()
                .Where(x => x.IsActive && x.IsVerified)
                .Select(x => x.ServiceType)
                .Distinct()
                .OrderBy(x => x)
                .ToListAsync();

        return View(providers);
    }

    // Resident provider registration.
    [HttpGet]
    [Authorize(Roles = "Resident")]
    public async Task<IActionResult> Register()
    {
        bool exists = await _db.ServiceProviders
            .AsNoTracking()
            .AnyAsync(x => x.UserId == ActorId);

        if (exists)
        {
            TempData["InfoMessage"] =
                "You already have a provider application.";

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
        if (!ModelState.IsValid)
            return View(model);

        try
        {
            await _providers.RegisterAsync(
                ActorId, model);

            TempData["SuccessMessage"] =
                "Provider application submitted. " +
                "An Admin must verify it before " +
                "you appear in the directory.";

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

    [HttpGet]
    [Authorize(Roles = "Resident")]
    public async Task<IActionResult> MyProfile()
    {
        var provider = await _db.ServiceProviders
            .AsNoTracking()
            .FirstOrDefaultAsync(
                x => x.UserId == ActorId);

        if (provider == null)
            return RedirectToAction(nameof(Register));

        return View("Profile", provider);
    }

    // Admin provider verification queue.
    [HttpGet]
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> Verify()
    {
        var providers = await _db.ServiceProviders
            .AsNoTracking()
            .OrderBy(x => x.IsVerified)
            .ThenByDescending(x => x.CreatedAt)
            .ToListAsync();

        return View(providers);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> Approve(int id)
    {
        if (id <= 0)
            return NotFound();

        try
        {
            await _providers.VerifyAsync(
                id, ActorId);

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

    // Admin may disable or reactivate a provider.
    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> SetActive(
        int id, bool active)
    {
        var provider = await _db.ServiceProviders
            .FirstOrDefaultAsync(x => x.Id == id);

        if (provider == null)
            return NotFound();

        provider.IsActive = active;

        await _db.SaveChangesAsync();

        TempData["SuccessMessage"] = active
            ? "Provider reactivated."
            : "Provider deactivated.";

        return RedirectToAction(nameof(Verify));
    }
}
