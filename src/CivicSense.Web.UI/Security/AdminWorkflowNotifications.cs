
using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Claims;
using System.Threading.Tasks;
using CivicSense.DataAccess;
using CivicSense.Entities;
using CivicSense.Facade.Interface;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.EntityFrameworkCore;

namespace CivicSense.Web.UI.Security
{
    public sealed class AdminWorkflowNotifier
    {
        public const string ProviderSubmitted =
            "ProviderApplicationSubmitted";

        public const string PrivateIssueReview =
            "PrivateServiceNeedsAdminReview";

        private readonly ApplicationDbContext _db;

        public AdminWorkflowNotifier(
            ApplicationDbContext db)
        {
            _db = db;
        }

        private async Task<List<int>> ActiveAdminsAsync()
        {
            return await _db.Users
                .AsNoTracking()
                .Where(x =>
                    x.IsActive &&
                    x.Role == UserRoleLookup.Admin)
                .Select(x => x.Id)
                .ToListAsync();
        }

        // ====================================
        // NEW PROVIDER APPLICATION
        // ====================================

        public async Task<int> NotifyProviderAsync(
            int providerId)
        {
            var provider = await _db.ServiceProviders
                .AsNoTracking()
                .Where(x =>
                    x.Id == providerId &&
                    x.IsActive &&
                    !x.IsVerified &&
                    x.ApplicationRejectionReason == null)
                .Select(x => new
                {
                    x.Id,
                    x.BusinessName,
                    x.ServiceType
                })
                .FirstOrDefaultAsync();

            if (provider == null)
                return 0;

            string prefix =
                $"Provider application #{provider.Id}: ";

            var existing = await _db.Notifications
                .AsNoTracking()
                .Where(x =>
                    x.NotificationType == ProviderSubmitted &&
                    x.Message.StartsWith(prefix))
                .Select(x => x.UserId)
                .ToListAsync();

            var existingIds = existing.ToHashSet();

            int created = 0;
            DateTime now = DateTime.UtcNow;

            foreach (int adminId in await ActiveAdminsAsync())
            {
                if (existingIds.Contains(adminId))
                    continue;

                _db.Notifications.Add(new Notification
                {
                    UserId = adminId,
                    IssueId = null,
                    Title = "New provider application",
                    Message =
                        prefix +
                        provider.BusinessName +
                        " applied for " +
                        provider.ServiceType +
                        ". Open Provider Applications to review.",
                    NotificationType = ProviderSubmitted,
                    CreatedAt = now
                });

                created++;
            }

            if (created > 0)
                await _db.SaveChangesAsync();

            return created;
        }

        // ====================================
        // NEW PRIVATE SERVICE REQUIREMENT
        // ====================================

        public async Task<int> NotifyPrivateIssueAsync(
            int needId)
        {
            var need = await _db.Set<PrivateServiceNeed>()
                .AsNoTracking()
                .Where(x =>
                    x.Id == needId &&
                    x.Status == PrivateServiceNeed.Pending)
                .Select(x => new
                {
                    x.IssueId,
                    x.RequestedServiceType
                })
                .FirstOrDefaultAsync();

            if (need == null)
                return 0;

            var existing = await _db.Notifications
                .AsNoTracking()
                .Where(x =>
                    x.NotificationType == PrivateIssueReview &&
                    x.IssueId == need.IssueId)
                .Select(x => x.UserId)
                .ToListAsync();

            var existingIds = existing.ToHashSet();

            int created = 0;
            DateTime now = DateTime.UtcNow;

            foreach (int adminId in await ActiveAdminsAsync())
            {
                if (existingIds.Contains(adminId))
                    continue;

                _db.Notifications.Add(new Notification
                {
                    UserId = adminId,
                    IssueId = need.IssueId,
                    Title = "Private issue needs assignment",
                    Message =
                        $"Private issue #{need.IssueId} " +
                        $"requires a provider of type " +
                        $"{need.RequestedServiceType}. " +
                        "Open Private Issue Assignment.",
                    NotificationType = PrivateIssueReview,
                    CreatedAt = now
                });

                created++;
            }

            if (created > 0)
                await _db.SaveChangesAsync();

            return created;
        }

        // ====================================
        // A PROVIDER CAN TAKE WORK NOW
        // ====================================

        // Tells administrators about requests that were kept
        // pending because nobody offered that service.
        public async Task<int> NotifyProviderAvailableAsync(
            int userId,
            IPermissionService permissions)
        {
            var provider = await ProviderEligibility
                .Eligible(_db)
                .AsNoTracking()
                .FirstOrDefaultAsync(x => x.UserId == userId);

            if (provider == null ||
                !await permissions.HasPermissionAsync(
                    userId, PermissionCodes.ServicesProcess))
            {
                return 0;
            }

            var waiting = await _db.Set<PrivateServiceNeed>()
                .AsNoTracking()
                .Where(x =>
                    x.Status ==
                        PrivateServiceNeed.WaitingForProvider &&
                    x.RequestedServiceType ==
                        provider.ServiceType &&
                    x.Issue.ReporterId != userId &&
                    !x.Issue.IsArchived)
                .OrderBy(x => x.CreatedAt)
                .Select(x => x.IssueId)
                .ToListAsync();

            if (waiting.Count == 0)
                return 0;

            // One unread message for each issue is enough.
            var unread = (await _db.Notifications
                .AsNoTracking()
                .Where(x =>
                    x.NotificationType ==
                        NotificationTypes.ProviderNowAvailable &&
                    !x.IsRead &&
                    x.IssueId.HasValue &&
                    waiting.Contains(x.IssueId.Value))
                .Select(x => new { x.UserId, x.IssueId })
                .ToListAsync())
                .Select(x => (x.UserId, x.IssueId!.Value))
                .ToHashSet();

            int created = 0;
            DateTime now = DateTime.UtcNow;

            foreach (int adminId in await ActiveAdminsAsync())
            {
                foreach (int issueId in waiting)
                {
                    if (unread.Contains((adminId, issueId)))
                        continue;

                    _db.Notifications.Add(new Notification
                    {
                        UserId = adminId,
                        IssueId = issueId,
                        Title = "Provider available for a waiting request",
                        Message =
                            $"{provider.BusinessName} can now do " +
                            $"{provider.ServiceType} work. Private " +
                            $"issue #{issueId} is waiting for a provider.",
                        NotificationType =
                            NotificationTypes.ProviderNowAvailable,
                        CreatedAt = now
                    });

                    created++;
                }
            }

            if (created > 0)
                await _db.SaveChangesAsync();

            return created;
        }

        // ====================================
        // EXISTING UNREVIEWED RECORDS
        // ====================================

        public async Task<int> SyncPendingAsync()
        {
            int created = 0;

            var providerIds = await _db.ServiceProviders
                .AsNoTracking()
                .Where(x =>
                    x.IsActive &&
                    !x.IsVerified &&
                    x.ApplicationRejectionReason == null)
                .Select(x => x.Id)
                .ToListAsync();

            foreach (int providerId in providerIds)
            {
                created += await NotifyProviderAsync(
                    providerId);
            }

            var needIds = await _db.Set<PrivateServiceNeed>()
                .AsNoTracking()
                .Where(x =>
                    x.Status == PrivateServiceNeed.Pending)
                .Select(x => x.Id)
                .ToListAsync();

            foreach (int needId in needIds)
            {
                created += await NotifyPrivateIssueAsync(
                    needId);
            }

            return created;
        }
    }

    // ===========================================
    // MVC SUBMISSION DETECTION
    // ===========================================

    public sealed class AdminWorkflowNotificationFilter
        : IAsyncActionFilter
    {
        private readonly ApplicationDbContext _db;
        private readonly AdminWorkflowNotifier _notifier;

        public AdminWorkflowNotificationFilter(
            ApplicationDbContext db,
            AdminWorkflowNotifier notifier)
        {
            _db = db;
            _notifier = notifier;
        }

        public async Task OnActionExecutionAsync(
            ActionExecutingContext context,
            ActionExecutionDelegate next)
        {
            var http = context.HttpContext;

            if (!HttpMethods.IsPost(
                http.Request.Method) ||
                http.User.Identity?.IsAuthenticated != true)
            {
                await next();
                return;
            }

            if (!int.TryParse(
                http.User.FindFirstValue(
                    ClaimTypes.NameIdentifier),
                out int actorId))
            {
                await next();
                return;
            }

            string controller =
                context.RouteData.Values["controller"]
                    ?.ToString() ?? "";

            string action =
                context.RouteData.Values["action"]
                    ?.ToString() ?? "";

            bool providerRegistration =
                controller.Equals(
                    "ServiceProvider",
                    StringComparison.OrdinalIgnoreCase) &&
                action.Equals(
                    "Register",
                    StringComparison.OrdinalIgnoreCase);

            bool privateIssueSubmission =
                (
                    controller.Equals(
                        "Issue",
                        StringComparison.OrdinalIgnoreCase) &&
                    action.Equals(
                        "Create",
                        StringComparison.OrdinalIgnoreCase)
                ) ||
                (
                    controller.Equals(
                        "PrivateService",
                        StringComparison.OrdinalIgnoreCase) &&
                    action.Equals(
                        "SelectType",
                        StringComparison.OrdinalIgnoreCase)
                );

            if (!providerRegistration &&
                !privateIssueSubmission)
            {
                await next();
                return;
            }

            int previousProviderId = 0;
            int previousNeedId = 0;

            if (providerRegistration)
            {
                previousProviderId =
                    await _db.ServiceProviders
                        .AsNoTracking()
                        .Where(x => x.UserId == actorId)
                        .Select(x => (int?)x.Id)
                        .MaxAsync() ?? 0;
            }

            if (privateIssueSubmission)
            {
                previousNeedId =
                    await _db.Set<PrivateServiceNeed>()
                        .AsNoTracking()
                        .Select(x => (int?)x.Id)
                        .MaxAsync() ?? 0;
            }

            // Run the original controller action first.
            var executed = await next();

            if (executed.Exception != null &&
                !executed.ExceptionHandled)
            {
                return;
            }

            if (providerRegistration)
            {
                var newProviderId =
                    await _db.ServiceProviders
                        .AsNoTracking()
                        .Where(x => x.UserId == actorId)
                        .Select(x => (int?)x.Id)
                        .MaxAsync() ?? 0;

                if (newProviderId > previousProviderId)
                {
                    await _notifier.NotifyProviderAsync(
                        newProviderId);
                }
            }

            if (privateIssueSubmission)
            {
                var newNeeds =
                    await _db.Set<PrivateServiceNeed>()
                        .AsNoTracking()
                        .Where(x =>
                            x.Id > previousNeedId &&
                            x.Issue.ReporterId == actorId)
                        .Select(x => x.Id)
                        .ToListAsync();

                foreach (int needId in newNeeds)
                {
                    await _notifier.NotifyPrivateIssueAsync(
                        needId);
                }
            }
        }
    }
}
