
using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using CivicSense.Facade.Interface;
using CivicSense.Web.UI.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CivicSense.Web.UI.Controllers;

[Authorize]
public sealed class CommunityController : Controller
{
    private readonly ICommunityFeedService _community;
    private readonly ICategoryService _categories;
    private readonly ICommunityEngagementService _engagement;

    public CommunityController(
        ICommunityFeedService community,
        ICategoryService categories,
        ICommunityEngagementService engagement)
    {
        _community = community;
        _categories = categories;
        _engagement = engagement;
    }

    private int CurrentUserId
    {
        get
        {
            string? value = User.FindFirstValue(
                ClaimTypes.NameIdentifier);

            if (!int.TryParse(value, out int id) || id <= 0)
            {
                throw new UnauthorizedAccessException(
                    "Invalid login session.");
            }

            return id;
        }
    }

    // GET /Community/Index
    // Stage 16 feed and search functionality.
    [HttpGet]
    public async Task<IActionResult> Index(
        string? q,
        int? categoryId,
        int page = 1,
        CancellationToken ct = default)
    {
        var feed = await _community.GetFeedAsync(
            q,
            categoryId,
            page,
            ct);

        var categories =
            await _categories.GetActiveAsync();

        return View(new CommunityFeedPageViewModel
        {
            Feed = feed,
            Categories = categories
        });
    }

    // GET /Community/Details/5
    [HttpGet]
    public async Task<IActionResult> Details(
        int id,
        CancellationToken ct = default)
    {
        if (id <= 0)
        {
            return NotFound();
        }

        var issue = await _community.GetDetailsAsync(
            id,
            ct);

        if (issue == null)
        {
            return NotFound();
        }

        var engagement = await _engagement.GetAsync(
            id,
            CurrentUserId,
            ct);

        if (engagement == null)
        {
            return NotFound();
        }

        return View(new CommunityDetailsPageViewModel
        {
            Issue = issue,
            Engagement = engagement
        });
    }

    // POST /Community/SetConfirmation/5
    // A Resident can confirm or withdraw confirmation.
    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Roles = "Resident")]
    public async Task<IActionResult> SetConfirmation(
        int id,
        bool confirmed,
        CancellationToken ct)
    {
        if (id <= 0)
        {
            return NotFound();
        }

        try
        {
            await _engagement.SetConfirmationAsync(
                id,
                CurrentUserId,
                confirmed,
                ct);

            TempData["SuccessMessage"] = confirmed
                ? "Your confirmation was recorded."
                : "Your confirmation was withdrawn.";
        }
        catch (KeyNotFoundException)
        {
            return NotFound();
        }
        catch (UnauthorizedAccessException)
        {
            return Forbid();
        }
        catch (ValidationException ex)
        {
            TempData["ErrorMessage"] = ex.Message;
        }

        return RedirectToAction(
            nameof(Details),
            new { id });
    }

    // POST /Community/AddComment/5
    // The community form cannot create internal notes.
    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Roles = "Resident")]
    public async Task<IActionResult> AddComment(
        int id,
        [FromForm] string? content,
        CancellationToken ct)
    {
        if (id <= 0)
        {
            return NotFound();
        }

        try
        {
            await _engagement.AddPublicCommentAsync(
                id,
                CurrentUserId,
                content,
                ct);

            TempData["SuccessMessage"] =
                "Your public comment was posted.";
        }
        catch (KeyNotFoundException)
        {
            return NotFound();
        }
        catch (UnauthorizedAccessException)
        {
            return Forbid();
        }
        catch (ValidationException ex)
        {
            TempData["ErrorMessage"] = ex.Message;
        }

        return RedirectToAction(
            nameof(Details),
            new { id });
    }
}
