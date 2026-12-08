
using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.IO;
using System.Linq;
using System.Security.Claims;
using System.Threading;
using System.Threading.Tasks;
using CivicSense.DataAccess;
using CivicSense.Facade.Interface;
using CivicSense.Web.UI.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace CivicSense.Web.UI.Controllers;

[Authorize]
public sealed class CommunityController : Controller
{
    private readonly ICommunityFeedService _community;
    private readonly ICategoryService _categories;
    private readonly ICommunityEngagementService _engagement;
    private readonly ApplicationDbContext _db;

    public CommunityController(
        ICommunityFeedService community,
        ICategoryService categories,
        ICommunityEngagementService engagement,
        ApplicationDbContext db)
    {
        _community = community;
        _categories = categories;
        _engagement = engagement;
        _db = db;
    }

    private int ActorId
    {
        get
        {
            return int.TryParse(
                User.FindFirstValue(ClaimTypes.NameIdentifier),
                out int id) && id > 0
                    ? id
                    : throw new UnauthorizedAccessException(
                        "Invalid login session.");
        }
    }

    [HttpGet]
    public async Task<IActionResult> Index(
        string? q,
        int? categoryId,
        int page = 1,
        CancellationToken ct = default)
    {
        var feed = await _community.GetFeedAsync(
            q, categoryId, page, ct);

        var categories = await _categories.GetActiveAsync();

        var ids = feed.Items.Select(x => x.Id).ToList();

        var images = new Dictionary<int, List<int>>();
        var confirmations = new Dictionary<int, int>();
        var comments = new Dictionary<int, int>();
        var mine = new HashSet<int>();

        if (ids.Count > 0)
        {
            var photoRows = await _db.IssueImages
                .AsNoTracking()
                .Where(x =>
                    ids.Contains(x.IssueId) &&
                    x.IsCurrent &&
                    !x.IsWithdrawn)
                .OrderBy(x => x.Id)
                .Select(x => new { x.Id, x.IssueId })
                .ToListAsync(ct);

            images = photoRows
                .GroupBy(x => x.IssueId)
                .ToDictionary(
                    x => x.Key,
                    x => x.Select(y => y.Id)
                        .Take(5).ToList());

            var confirmationRows = await _db.IssueConfirmations
                .AsNoTracking()
                .Where(x =>
                    ids.Contains(x.IssueId) &&
                    x.IsConfirmed)
                .Select(x => new { x.IssueId, x.UserId })
                .ToListAsync(ct);

            confirmations = confirmationRows
                .GroupBy(x => x.IssueId)
                .ToDictionary(x => x.Key, x => x.Count());

            mine = confirmationRows
                .Where(x => x.UserId == ActorId)
                .Select(x => x.IssueId)
                .ToHashSet();

            var commentRows = await _db.IssueComments
                .AsNoTracking()
                .Where(x =>
                    ids.Contains(x.IssueId) &&
                    !x.IsInternal &&
                    !x.IsDeleted)
                .GroupBy(x => x.IssueId)
                .Select(x => new
                {
                    IssueId = x.Key,
                    Count = x.Count()
                })
                .ToListAsync(ct);

            comments = commentRows.ToDictionary(
                x => x.IssueId, x => x.Count);
        }

        ViewBag.ImagesByIssue = images;
        ViewBag.ConfirmationCounts = confirmations;
        ViewBag.CommentCounts = comments;
        ViewBag.MyConfirmations = mine;

        return View(new CommunityFeedPageViewModel
        {
            Feed = feed,
            Categories = categories
        });
    }

    [HttpGet]
    public async Task<IActionResult> Details(
        int id, CancellationToken ct = default)
    {
        if (id <= 0) return NotFound();

        var issue = await _community.GetDetailsAsync(id, ct);
        if (issue == null) return NotFound();

        var engagement = await _engagement.GetAsync(
            id, ActorId, ct);

        if (engagement == null) return NotFound();

        ViewBag.PhotoIds = await _db.IssueImages
            .AsNoTracking()
            .Where(x =>
                x.IssueId == id &&
                x.IsCurrent &&
                !x.IsWithdrawn)
            .OrderBy(x => x.Id)
            .Select(x => x.Id)
            .Take(5)
            .ToListAsync(ct);

        return View(new CommunityDetailsPageViewModel
        {
            Issue = issue,
            Engagement = engagement
        });
    }

    [HttpGet]
    public async Task<IActionResult> Photo(
        int id,
        [FromServices] IWebHostEnvironment environment,
        CancellationToken ct = default)
    {
        if (id <= 0) return NotFound();

        var image = await _db.IssueImages
            .AsNoTracking()
            .Where(x =>
                x.Id == id &&
                x.IsCurrent &&
                !x.IsWithdrawn)
            .Select(x => new
            {
                x.IssueId,
                x.FilePath,
                x.ContentType
            })
            .SingleOrDefaultAsync(ct);

        if (image == null) return NotFound();

        if (await _community.GetDetailsAsync(
            image.IssueId, ct) == null)
            return NotFound();

        if (image.ContentType is not (
            "image/jpeg" or "image/png" or "image/webp"))
            return NotFound();

        string name = image.FilePath;

        if (string.IsNullOrWhiteSpace(name) ||
            Path.GetFileName(name) != name ||
            Path.IsPathRooted(name) ||
            name.Contains('/') ||
            name.Contains('\\'))
            return NotFound();

        string path = Path.Combine(
            environment.ContentRootPath,
            "PrivateIssueEvidence",
            name);

        if (!System.IO.File.Exists(path))
            return NotFound();

        Response.Headers.CacheControl =
            "private, no-store, max-age=0";

        Response.Headers.XContentTypeOptions = "nosniff";

        return PhysicalFile(
            path, image.ContentType,
            enableRangeProcessing: false);
    }

    [HttpGet]
    public async Task<IActionResult> Engagement(
        int id,
        int page = 1,
        int? focusCommentId = null,
        CancellationToken ct = default)
    {
        if (id <= 0) return NotFound();

        var result = await _engagement.GetPageAsync(
            id, ActorId, page, focusCommentId, ct);

        if (result == null) return NotFound();

        Response.Headers.CacheControl =
            "private, no-store, max-age=0";

        return Json(ToDiscussionResult(result));
    }

    private static object ToDiscussionResult(
        CivicSense.Facade.DTOs.CommunityEngagementDto data)
    {
        return new
        {
            confirmationCount = data.ConfirmationCount,
            currentUserConfirmed = data.CurrentUserConfirmed,
            publicCommentCount = data.PublicCommentCount,
            page = data.CommentPage,
            totalPages = data.CommentTotalPages,
            topLevelCount = data.TopLevelCommentCount,
            comments = data.Comments.Select(x => new
            {
                id = x.Id,
                parentCommentId = x.ParentCommentId,
                content = x.Content,
                createdAt = x.CreatedAt,
                updatedAt = x.UpdatedAt,
                isDeleted = x.IsDeleted,
                isMine = x.IsMine
            })
        };
    }

    private async Task<IActionResult> UpdatedAsync(
        int issueId, int page,
        int? focusCommentId,
        CancellationToken ct)
    {
        var result = await _engagement.GetPageAsync(
            issueId, ActorId, page, focusCommentId, ct);

        return result == null
            ? NotFound()
            : Json(ToDiscussionResult(result));
    }

    private static IActionResult Failure(Exception ex)
    {
        return ex switch
        {
            KeyNotFoundException => new NotFoundResult(),
            UnauthorizedAccessException => new ForbidResult(),
            ValidationException e =>
                new BadRequestObjectResult(new { error = e.Message }),
            _ => new StatusCodeResult(500)
        };
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Roles = "Resident")]
    public async Task<IActionResult> ToggleConfirmation(
        int id, CancellationToken ct = default)
    {
        if (id <= 0) return NotFound();

        try
        {
            var current = await _engagement.GetAsync(
                id, ActorId, ct);

            if (current == null) return NotFound();

            await _engagement.SetConfirmationAsync(
                id, ActorId,
                !current.CurrentUserConfirmed, ct);

            var updated = await _engagement.GetAsync(
                id, ActorId, ct);

            return Json(new
            {
                confirmed = updated!.CurrentUserConfirmed,
                count = updated.ConfirmationCount
            });
        }
        catch (Exception ex) when (
            ex is KeyNotFoundException or
            UnauthorizedAccessException or
            ValidationException)
        {
            return Failure(ex);
        }
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Roles = "Resident")]
    public async Task<IActionResult> AddCommentAjax(
        int id,
        [FromForm] string? content,
        CancellationToken ct = default)
    {
        try
        {
            await _engagement.AddPublicCommentAsync(
                id, ActorId, content, ct);

            return await UpdatedAsync(id, 1, null, ct);
        }
        catch (Exception ex) when (
            ex is KeyNotFoundException or
            UnauthorizedAccessException or
            ValidationException)
        {
            return Failure(ex);
        }
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Roles = "Resident")]
    public async Task<IActionResult> AddReplyAjax(
        int id,
        [FromForm] int parentCommentId,
        [FromForm] string? content,
        CancellationToken ct = default)
    {
        try
        {
            await _engagement.AddReplyAsync(
                id, ActorId,
                parentCommentId, content, ct);

            return await UpdatedAsync(
                id, 1, parentCommentId, ct);
        }
        catch (Exception ex) when (
            ex is KeyNotFoundException or
            UnauthorizedAccessException or
            ValidationException)
        {
            return Failure(ex);
        }
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Roles = "Resident")]
    public async Task<IActionResult> EditCommentAjax(
        int id,
        [FromForm] int commentId,
        [FromForm] string? content,
        CancellationToken ct = default)
    {
        try
        {
            await _engagement.EditCommentAsync(
                id, ActorId, commentId, content, ct);

            return await UpdatedAsync(
                id, 1, commentId, ct);
        }
        catch (Exception ex) when (
            ex is KeyNotFoundException or
            UnauthorizedAccessException or
            ValidationException)
        {
            return Failure(ex);
        }
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Roles = "Resident")]
    public async Task<IActionResult> DeleteCommentAjax(
        int id,
        [FromForm] int commentId,
        CancellationToken ct = default)
    {
        try
        {
            await _engagement.DeleteCommentAsync(
                id, ActorId, commentId, ct);

            return await UpdatedAsync(
                id, 1, commentId, ct);
        }
        catch (Exception ex) when (
            ex is KeyNotFoundException or
            UnauthorizedAccessException or
            ValidationException)
        {
            return Failure(ex);
        }
    }

    // Original form endpoints stay supported.
    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Roles = "Resident")]
    public async Task<IActionResult> SetConfirmation(
        int id, bool confirmed,
        CancellationToken ct = default)
    {
        try
        {
            await _engagement.SetConfirmationAsync(
                id, ActorId, confirmed, ct);

            TempData["SuccessMessage"] =
                "Confirmation updated.";
        }
        catch (Exception ex) when (
            ex is KeyNotFoundException or
            UnauthorizedAccessException or
            ValidationException)
        {
            return Failure(ex);
        }

        return RedirectToAction(nameof(Details), new { id });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Roles = "Resident")]
    public async Task<IActionResult> AddComment(
        int id,
        [FromForm] string? content,
        CancellationToken ct = default)
    {
        try
        {
            await _engagement.AddPublicCommentAsync(
                id, ActorId, content, ct);

            TempData["SuccessMessage"] = "Comment posted.";
        }
        catch (Exception ex) when (
            ex is KeyNotFoundException or
            UnauthorizedAccessException or
            ValidationException)
        {
            return Failure(ex);
        }

        return RedirectToAction(nameof(Details), new { id });
    }
}
