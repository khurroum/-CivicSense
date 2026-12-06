
using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using System.Text.Json;
using CivicSense.API.Services;
using CivicSense.DataAccess;
using CivicSense.Entities;
using CivicSense.Facade.DTOs;
using CivicSense.Facade.Interface;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;

namespace CivicSense.API.Controllers;

[ApiController]
[Route("api/ai-triage")]
[Authorize(Policy = "AiModeration")]
public sealed class AiTriageController : ControllerBase
{
    private readonly IIssueService _issues;
    private readonly ICategoryService _categories;
    private readonly IAIAnalysisService _analyses;
    private readonly IAiTriageProvider _provider;
    private readonly ApplicationDbContext _db;
    private readonly ILogger<AiTriageController> _logger;

    public AiTriageController(
        IIssueService issues,
        ICategoryService categories,
        IAIAnalysisService analyses,
        IAiTriageProvider provider,
        ApplicationDbContext db,
        ILogger<AiTriageController> logger)
    {
        _issues = issues;
        _categories = categories;
        _analyses = analyses;
        _provider = provider;
        _db = db;
        _logger = logger;
    }

    private int ActorId => int.Parse(
        User.FindFirstValue(
            ClaimTypes.NameIdentifier)!);

    private async Task<IssueDto?> GetPublicIssueAsync(
        int issueId)
    {
        if (issueId <= 0)
        {
            return null;
        }

        var issue = await _issues.GetByIdAsync(
            issueId,
            ActorId);

        if (issue?.IssueType !=
            IssueTypeLookup.PublicCivic)
        {
            return null;
        }

        return issue;
    }

    // GET api/ai-triage/status

    // GET api/ai-triage/status
    // Protected by the existing Admin authorization.
    [HttpGet("status")]
    public async Task<ActionResult<AiTriageStatusDto>> Status(
        CancellationToken ct)
    {
        // True only when:
        // 1. AI:Enabled is true,
        // 2. Ollama is reachable,
        // 3. the configured model is installed.
        bool available =
            await _provider.IsAvailableAsync(ct);

        return Ok(new AiTriageStatusDto
        {
            Configured = available
        });
    }

    // GET api/ai-triage/issues/5/history
    [HttpGet("issues/{id:int}/history")]
    public async Task<ActionResult<
        List<AiTriageHistoryDto>>> History(
        int id,
        CancellationToken ct)
    {
        if (await GetPublicIssueAsync(id) == null)
        {
            return NotFound();
        }

        var records = await _db.AIAnalyses
            .AsNoTracking()
            .Where(x => x.IssueId == id)
            .OrderByDescending(x => x.CreatedAt)
            .ThenByDescending(x => x.Id)
            .Take(20)
            .Select(x => new AiTriageHistoryDto
            {
                Id = x.Id,
                IssueId = x.IssueId,

                Provider = x.Provider,
                ModelName = x.ModelName,

                SuggestedCategoryId =
                    x.SuggestedCategoryId,

                SuggestedPriority =
                    x.SuggestedPriority,

                SuggestedSummary =
                    x.SuggestedSummary,

                Explanation = x.Explanation,

                ConfidenceScore =
                    x.ConfidenceScore,

                IsReviewed = x.IsReviewed,
                ReviewedAt = x.ReviewedAt,
                CreatedAt = x.CreatedAt
            })
            .ToListAsync(ct);

        return Ok(records);
    }

    // POST api/ai-triage/issues/5/generate
    [HttpPost("issues/{id:int}/generate")]
    [EnableRateLimiting("ai-triage")]
    public async Task<IActionResult> Generate(
        int id,
        [FromBody] AiTriageGenerateRequest request,
        CancellationToken ct)
    {
        var issue = await GetPublicIssueAsync(id);

        if (issue == null)
        {
            return NotFound();
        }

        if (!_provider.IsConfigured)
        {
            return StatusCode(503, new
            {
                message = "AI provider not configured."
            });
        }

        if (request.RowVersion == null ||
            request.RowVersion.Length != 8 ||
            !request.RowVersion.SequenceEqual(
                issue.RowVersion))
        {
            return Conflict(new
            {
                message = "Issue has changed. Reload it."
            });
        }

        try
        {
            var categories =
                await _categories.GetActiveAsync();

            var suggestion =
                await _provider.GenerateAsync(
                    issue,
                    categories,
                    ct);

            // Check for a report update while
            // the external model was running.
            var latest = await GetPublicIssueAsync(id);

            if (latest == null ||
                !latest.RowVersion.SequenceEqual(
                    request.RowVersion))
            {
                return Conflict(new
                {
                    message = "Issue changed during analysis."
                });
            }

            var saved =
                await _analyses.RecordSuggestionAsync(
                    suggestion);

            return Ok(new
            {
                analysisId = saved.Id
            });
        }
        catch (Exception ex) when (
            ex is HttpRequestException or
            JsonException or
            ValidationException or
            InvalidOperationException or
            KeyNotFoundException)
        {
            _logger.LogWarning(
                ex,
                "AI analysis failed for issue {IssueId}.",
                id);

            return StatusCode(503, new
            {
                message = "Unable to generate AI analysis."
            });
        }
    }

    // POST api/ai-triage/issues/5/review/11
    [HttpPost("issues/{id:int}/review/{analysisId:int}")]
    public async Task<IActionResult> Review(
        int id,
        int analysisId,
        CancellationToken ct)
    {
        if (await GetPublicIssueAsync(id) == null)
        {
            return NotFound();
        }

        bool belongsToIssue =
            await _db.AIAnalyses
                .AsNoTracking()
                .AnyAsync(
                    x => x.Id == analysisId &&
                         x.IssueId == id,
                    ct);

        if (!belongsToIssue)
        {
            return NotFound();
        }

        try
        {
            await _analyses.ReviewAsync(
                analysisId,
                ActorId);

            return NoContent();
        }
        catch (ValidationException)
        {
            return Conflict(new
            {
                message = "Analysis already reviewed."
            });
        }
    }
}
