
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

[Authorize(Roles = "Resident")]
public sealed class ServiceRequestController : Controller
{
    private readonly ApplicationDbContext _db;
    private readonly IServiceRequestService _requests;

    public ServiceRequestController(
        ApplicationDbContext db,
        IServiceRequestService requests)
    {
        _db = db;
        _requests = requests;
    }

    private int ActorId
    {
        get
        {
            string? raw = User.FindFirstValue(
                ClaimTypes.NameIdentifier);

            if (!int.TryParse(raw, out int id) || id <= 0)
            {
                throw new UnauthorizedAccessException(
                    "Invalid authentication session.");
            }

            return id;
        }
    }

    // ==========================================
    // MY REQUESTS + PROVIDER REQUESTS
    // ==========================================

    [HttpGet]
    public async Task<IActionResult> Index()
    {
        int actorId = ActorId;

        int? providerId = await _db.ServiceProviders
            .AsNoTracking()
            .Where(x =>
                x.UserId == actorId &&
                x.IsVerified &&
                x.IsActive)
            .Select(x => (int?)x.Id)
            .FirstOrDefaultAsync();

        var requests = await _db.ServiceRequests
            .AsNoTracking()
            .Include(x => x.ServiceProvider)
            .Where(x =>
                x.UserId == actorId ||
                (
                    providerId.HasValue &&
                    x.ServiceProviderId == providerId.Value
                ))
            .OrderByDescending(x => x.CreatedAt)
            .ToListAsync();

        ViewBag.ProviderId = providerId;

        return View(requests);
    }

    // ==========================================
    // CREATE SERVICE REQUEST - GET
    // ==========================================

    [HttpGet]
    public async Task<IActionResult> Create(
        int providerId,
        int? issueId = null)
    {
        if (providerId <= 0)
            return NotFound();

        int actorId = ActorId;

        var provider = await _db.ServiceProviders
            .AsNoTracking()
            .FirstOrDefaultAsync(x =>
                x.Id == providerId &&
                x.IsActive &&
                x.IsVerified);

        if (provider == null)
            return NotFound();

        if (provider.UserId == actorId)
        {
            TempData["ErrorMessage"] =
                "You cannot request a service from yourself.";

            return RedirectToAction(
                "Index",
                "ServiceProvider");
        }

        var model = new ServiceRequestCreateDto
        {
            ServiceProviderId = providerId,
            IssueId = null,
            Description = string.Empty,
            ServiceAddress = string.Empty
        };

        if (issueId.HasValue)
        {
            var issue = await _db.Issues
                .AsNoTracking()
                .FirstOrDefaultAsync(x =>
                    x.Id == issueId.Value &&
                    x.ReporterId == actorId &&
                    x.IssueType ==
                        IssueTypeLookup.PersonalPrivate &&
                    !x.IsArchived);

            if (issue == null)
                return NotFound();

            model.IssueId = issue.Id;

            model.Description =
                issue.Title + Environment.NewLine +
                issue.Description;

            model.ServiceAddress = issue.Address;
        }

        await PrepareCreateViewAsync(providerId);

        return View(model);
    }

    // ==========================================
    // CREATE SERVICE REQUEST - POST
    // ==========================================

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(
        ServiceRequestCreateDto model)
    {
        if (model.ServiceProviderId <= 0)
        {
            ModelState.AddModelError(
                nameof(model.ServiceProviderId),
                "Select a valid service provider.");
        }

        if (!ModelState.IsValid)
        {
            await PrepareCreateViewAsync(
                model.ServiceProviderId);

            return View(model);
        }

        try
        {
            // The existing service validates:
            // - Active Resident account
            // - Verified, active provider
            // - No self-booking
            // - Private issue ownership
            // - Required description and address

            ServiceRequestDto result =
                await _requests.CreateAsync(
                    ActorId,
                    model);

            TempData["SuccessMessage"] =
                "Your service request has been submitted. " +
                "The provider can now review it.";

            return RedirectToAction(
                nameof(Details),
                new { id = result.Id });
        }
        catch (ValidationException ex)
        {
            ModelState.AddModelError(
                string.Empty,
                ex.Message);
        }
        catch (UnauthorizedAccessException)
        {
            return Forbid();
        }

        await PrepareCreateViewAsync(
            model.ServiceProviderId);

        return View(model);
    }

    // ==========================================
    // PREPARE CREATE FORM
    // ==========================================

    private async Task PrepareCreateViewAsync(
        int providerId)
    {
        int actorId = ActorId;

        ViewBag.Provider = await _db.ServiceProviders
            .AsNoTracking()
            .FirstOrDefaultAsync(x =>
                x.Id == providerId &&
                x.IsActive &&
                x.IsVerified);

        // IMPORTANT:
        // Return actual Issue objects, not an anonymous
        // projection, so the Razor view can safely use
        // IEnumerable<Issue> without dynamic binding.

        ViewBag.PrivateIssues = await _db.Issues
            .AsNoTracking()
            .Where(x =>
                x.ReporterId == actorId &&
                x.IssueType ==
                    IssueTypeLookup.PersonalPrivate &&
                !x.IsArchived)
            .OrderByDescending(x => x.CreatedAt)
            .ToListAsync();
    }

    // ==========================================
    // SERVICE REQUEST DETAILS
    // ==========================================

    [HttpGet]
    public async Task<IActionResult> Details(int id)
    {
        if (id <= 0)
            return NotFound();

        int actorId = ActorId;

        var request = await _db.ServiceRequests
            .AsNoTracking()
            .Include(x => x.ServiceProvider)
            .Include(x => x.Issue)
            .FirstOrDefaultAsync(x => x.Id == id);

        if (request == null)
            return NotFound();

        bool isCustomer =
            request.UserId == actorId;

        bool isProvider =
            request.ServiceProvider.UserId == actorId &&
            request.ServiceProvider.IsVerified &&
            request.ServiceProvider.IsActive;

        // Prevent a third party from viewing the
        // customer's address or private issue details.
        if (!isCustomer && !isProvider)
            return NotFound();

        ViewBag.IsCustomer = isCustomer;
        ViewBag.IsProvider = isProvider;

        return View(request);
    }

    // ==========================================
    // UPDATE REQUEST STATUS
    // ==========================================

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> UpdateStatus(
        int id,
        byte newStatus)
    {
        if (id <= 0)
            return NotFound();

        try
        {
            // Valid transitions are handled by
            // ServiceRequestService.UpdateStatusAsync:
            //
            // Customer:
            // Pending -> Cancelled
            //
            // Provider:
            // Pending -> Accepted / Rejected
            // Accepted -> InProgress
            // InProgress -> Completed

            await _requests.UpdateStatusAsync(
                id,
                ActorId,
                newStatus);

            TempData["SuccessMessage"] =
                "Service request status updated.";
        }
        catch (KeyNotFoundException)
        {
            return NotFound();
        }
        catch (ValidationException ex)
        {
            TempData["ErrorMessage"] =
                ex.Message;
        }
        catch (UnauthorizedAccessException)
        {
            return Forbid();
        }

        return RedirectToAction(
            nameof(Details),
            new { id });
    }
}
