
using System.Net;
using System.Security.Claims;
using System.Text.Json;
using CivicSense.Entities;
using CivicSense.Facade.Interface;
using CivicSense.Web.UI.Models;
using CivicSense.Web.UI.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CivicSense.Web.UI.Controllers;

[Authorize(
    Roles = "Admin",
    Policy = PermissionCodes.ModerateIssues)]
public sealed class AIAnalysisController : Controller
{
    private readonly IIssueService _issues;
    private readonly ICategoryService _categories;
    private readonly AiTriageApiClient _api;
    private readonly ILogger<AIAnalysisController> _logger;

    public AIAnalysisController(
        IIssueService issues,
        ICategoryService categories,
        AiTriageApiClient api,
        ILogger<AIAnalysisController> logger)
    {
        _issues = issues;
        _categories = categories;
        _api = api;
        _logger = logger;
    }

    private int ActorId
    {
        get
        {
            string? value = User.FindFirstValue(
                ClaimTypes.NameIdentifier);

            if (!int.TryParse(value, out int id) ||
                id <= 0)
            {
                throw new UnauthorizedAccessException(
                    "Invalid login session.");
            }

            return id;
        }
    }

    // GET /AIAnalysis/Index/5
    [HttpGet]
    public async Task<IActionResult> Index(int id)
    {
        if (id <= 0)
        {
            return NotFound();
        }

        var issue = await _issues.GetByIdAsync(
            id,
            ActorId);

        if (issue == null ||
            issue.IssueType != IssueTypeLookup.PublicCivic)
        {
            return NotFound();
        }

        var categories =
            await _categories.GetActiveAsync();

        var model = new AiTriagePageViewModel
        {
            Issue = issue,

            CategoryNames = categories.ToDictionary(
                x => x.Id,
                x => x.Name)
        };

        try
        {
            model.ProviderConfigured =
                await _api.IsConfiguredAsync(
                    ActorId,
                    HttpContext.RequestAborted);

            model.History =
                await _api.GetHistoryAsync(
                    id,
                    ActorId,
                    HttpContext.RequestAborted);
        }
        catch (Exception ex) when (
            ex is HttpRequestException or
            JsonException or
            InvalidOperationException or
            TaskCanceledException)
        {
            _logger.LogWarning(
                ex,
                "AI API unavailable for issue {IssueId}.",
                id);

            ViewData["AiApiError"] =
                "Could not connect to CivicSense.API. " +
                "The normal issue workflow is unaffected.";

            model.ProviderConfigured = false;
        }

        return View(model);
    }

    // POST /AIAnalysis/Generate/5
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Generate(int id)
    {
        if (id <= 0)
        {
            return NotFound();
        }

        var issue = await _issues.GetByIdAsync(
            id,
            ActorId);

        if (issue == null ||
            issue.IssueType != IssueTypeLookup.PublicCivic)
        {
            return NotFound();
        }

        try
        {
            await _api.GenerateAsync(
                id,
                issue.RowVersion,
                ActorId,
                HttpContext.RequestAborted);

            TempData["SuccessMessage"] =
                "AI suggestion saved successfully. " +
                "An Admin must review it.";
        }
        catch (HttpRequestException ex)
        {
            _logger.LogWarning(
                ex,
                "AI generation failed for issue {IssueId}.",
                id);

            TempData["ErrorMessage"] =
                ex.StatusCode switch
                {
                    HttpStatusCode.Conflict =>
                        "The issue was updated. " +
                        "Reload it before trying again.",

                    HttpStatusCode.TooManyRequests =>
                        "AI rate limit reached. Try again later.",

                    HttpStatusCode.Unauthorized
                        or HttpStatusCode.Forbidden =>
                        "API authentication or permission failed.",

                    _ =>
                        "AI analysis is unavailable. " +
                        "You can continue manual review."
                };
        }
        catch (Exception ex) when (
            ex is InvalidOperationException or
            JsonException or
            TaskCanceledException)
        {
            _logger.LogWarning(
                ex,
                "Unable to reach the AI API.");

            TempData["ErrorMessage"] =
                "Could not connect to CivicSense.API.";
        }

        return RedirectToAction(
            nameof(Index),
            new { id });
    }

    // POST /AIAnalysis/MarkReviewed/5
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> MarkReviewed(
        int id,
        int analysisId)
    {
        if (id <= 0 || analysisId <= 0)
        {
            return NotFound();
        }

        var issue = await _issues.GetByIdAsync(
            id,
            ActorId);

        if (issue == null ||
            issue.IssueType != IssueTypeLookup.PublicCivic)
        {
            return NotFound();
        }

        try
        {
            await _api.MarkReviewedAsync(
                id,
                analysisId,
                ActorId,
                HttpContext.RequestAborted);

            TempData["SuccessMessage"] =
                "AI suggestion marked as reviewed.";
        }
        catch (HttpRequestException ex)
        {
            _logger.LogWarning(
                ex,
                "AI review failed for issue {IssueId}.",
                id);

            TempData["ErrorMessage"] =
                ex.StatusCode == HttpStatusCode.Conflict
                    ? "This suggestion was already reviewed."
                    : "Could not review this suggestion.";
        }
        catch (Exception ex) when (
            ex is InvalidOperationException or
            TaskCanceledException)
        {
            _logger.LogWarning(
                ex,
                "Unable to reach the AI API.");

            TempData["ErrorMessage"] =
                "Could not connect to CivicSense.API.";
        }

        return RedirectToAction(
            nameof(Index),
            new { id });
    }
}
