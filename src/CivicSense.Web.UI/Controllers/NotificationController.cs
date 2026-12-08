
using System;
using System.Linq;
using System.Security.Claims;
using System.Threading.Tasks;
using CivicSense.DataAccess;
using CivicSense.Facade.Interface;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace CivicSense.Web.UI.Controllers;

[Authorize]
public sealed class NotificationController : Controller
{
    private readonly INotificationService _notifications;
    private readonly IAntiforgery _antiforgery;
    private readonly ApplicationDbContext _db;

    public NotificationController(
        INotificationService notifications,
        IAntiforgery antiforgery,
        ApplicationDbContext db)
    {
        _notifications = notifications;
        _antiforgery = antiforgery;
        _db = db;
    }

    private int ActorId =>
        int.TryParse(
            User.FindFirstValue(ClaimTypes.NameIdentifier),
            out int id) && id > 0
            ? id
            : throw new UnauthorizedAccessException(
                "Invalid login session.");

    [HttpGet]
    public async Task<IActionResult> Index()
    {
        var mine = await _notifications.GetMineAsync(ActorId);

        Response.Headers.CacheControl =
            "private, no-store, max-age=0";

        return View(mine
            .OrderByDescending(x => x.CreatedAt)
            .ToList());
    }

    [HttpGet]
    public async Task<IActionResult> Preview()
    {
        var items = await _notifications.GetMineAsync(ActorId);

        var token = _antiforgery.GetAndStoreTokens(
            HttpContext).RequestToken;

        Response.Headers.CacheControl =
            "private, no-store, max-age=0";

        return Json(new
        {
            unreadCount = items.Count(x => !x.IsRead),
            requestVerificationToken = token,
            items = items
                .OrderByDescending(x => x.CreatedAt)
                .Take(8)
                .Select(x => new
                {
                    id = x.Id,
                    issueId = x.IssueId,
                    notificationType = x.NotificationType,
                    title = x.Title,
                    message = x.Message,
                    isRead = x.IsRead,
                    createdAt = x.CreatedAt
                })
                .ToList()
        });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Open(int id)
    {
        if (id <= 0) return NotFound();

        // Query is scoped to this user before
        // retrieving the notification's comment ID.
        var item = await _db.Notifications
            .AsNoTracking()
            .Where(x =>
                x.Id == id &&
                x.UserId == ActorId)
            .Select(x => new
            {
                x.Id,
                x.IssueId,
                x.CommentId,
                x.NotificationType
            })
            .SingleOrDefaultAsync();

        if (item == null) return NotFound();

        try
        {
            await _notifications.MarkReadAsync(
                item.Id, ActorId);
        }
        catch (System.Collections.Generic.KeyNotFoundException)
        {
            return NotFound();
        }
        catch (UnauthorizedAccessException)
        {
            return Forbid();
        }

        if (item.IssueId is not > 0)
            return RedirectToAction(nameof(Index));

        bool discussion =
            item.NotificationType == "CommunityComment" ||
            item.NotificationType == "CommunityReply";

        if (discussion)
        {
            return RedirectToAction(
                "Details",
                "Community",
                new
                {
                    id = item.IssueId.Value,
                    discussion = true,
                    commentId = item.CommentId
                });
        }

        return RedirectToAction(
            "Details",
            "Issue",
            new { id = item.IssueId.Value });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> MarkRead(int id)
    {
        if (id <= 0) return NotFound();

        try
        {
            await _notifications.MarkReadAsync(id, ActorId);
        }
        catch (System.Collections.Generic.KeyNotFoundException)
        {
            return NotFound();
        }
        catch (UnauthorizedAccessException)
        {
            return Forbid();
        }

        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> MarkAllRead()
    {
        var items = await _notifications.GetMineAsync(ActorId);

        foreach (var item in items.Where(x => !x.IsRead))
        {
            await _notifications.MarkReadAsync(
                item.Id, ActorId);
        }

        TempData["SuccessMessage"] =
            "All notifications marked as read.";

        return RedirectToAction(nameof(Index));
    }
}
