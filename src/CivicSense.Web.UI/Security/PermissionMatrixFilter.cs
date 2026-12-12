
using System;
using System.Security.Claims;
using System.Threading.Tasks;
using CivicSense.Entities;
using CivicSense.Facade.Interface;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace CivicSense.Web.UI.Security
{
    public sealed class PermissionMatrixFilter
        : IAsyncActionFilter
    {
        private readonly IPermissionService _permissions;

        public PermissionMatrixFilter(
            IPermissionService permissions)
        {
            _permissions = permissions;
        }

        public async Task OnActionExecutionAsync(
            ActionExecutingContext context,
            ActionExecutionDelegate next)
        {
            var principal = context.HttpContext.User;

            if (principal.Identity?.IsAuthenticated != true)
            {
                // Authentication middleware and existing
                // controller attributes handle anonymous users.
                await next();
                return;
            }

            if (!int.TryParse(
                principal.FindFirstValue(
                    ClaimTypes.NameIdentifier),
                out int actorId) || actorId <= 0)
            {
                context.Result = new ForbidResult();
                return;
            }

            string controller =
                context.RouteData.Values["controller"]
                    ?.ToString() ?? "";

            string action =
                context.RouteData.Values["action"]
                    ?.ToString() ?? "";

            // Provider applicants can view their profile
            // before approval, while verified providers
            // can use Providers.ManageOwn instead.
            if (controller.Equals(
                    "ServiceProvider",
                    StringComparison.OrdinalIgnoreCase) &&
                action.Equals(
                    "MyProfile",
                    StringComparison.OrdinalIgnoreCase))
            {
                bool canApply =
                    await _permissions.HasPermissionAsync(
                        actorId,
                        PermissionCodes.ProvidersApply);

                bool canManage =
                    await _permissions.HasPermissionAsync(
                        actorId,
                        PermissionCodes.ProvidersManageOwn);

                if (!canApply && !canManage)
                {
                    context.Result = new ForbidResult();
                    return;
                }

                await next();
                return;
            }

            string? required =
                ResolvePermission(controller, action);

            if (required == null)
            {
                await next();
                return;
            }

            bool allowed =
                await _permissions.HasPermissionAsync(
                    actorId, required);

            if (!allowed)
            {
                context.Result = new ForbidResult();
                return;
            }

            await next();
        }

        private static string? ResolvePermission(
            string controller,
            string action)
        {
            string c = controller.ToLowerInvariant();
            string a = action.ToLowerInvariant();

            // ==================================
            // PRIVATE SERVICE PROVIDERS
            // ==================================

            if (c == "serviceprovider")
            {
                return a switch
                {
                    "index" =>
                        PermissionCodes.ProvidersView,

                    "register" =>
                        PermissionCodes.ProvidersApply,

                    "verify" =>
                        PermissionCodes.ProvidersReview,

                    "takeaction" =>
                        PermissionCodes.ManageAccess,

                    "approve" or "setactive" =>
                        PermissionCodes.ProvidersVerify,

                    _ => null
                };
            }

            // ==================================
            // PRIVATE SERVICE REVIEW
            // ==================================

            if (c == "privateservice")
            {
                return a switch
                {
                    "myissues" =>
                        PermissionCodes.ServicesViewOwn,

                    "selecttype" =>
                        PermissionCodes.ServicesRequest,

                    "index" or "details" =>
                        PermissionCodes.ProvidersReview,

                    "assign" or "reject" =>
                        PermissionCodes.ProvidersAssign,

                    _ => null
                };
            }

            // ==================================
            // SERVICE REQUEST MANAGEMENT
            // ==================================

            if (c == "servicerequest")
            {
                return a switch
                {
                    "index" or "details" =>
                        PermissionCodes.ServicesViewOwn,

                    // Old direct-booking action is
                    // blocked by its controller.
                    "create" =>
                        PermissionCodes.ServicesRequest,

                    // Customer and provider permissions
                    // differ; the controller checks both
                    // ownership and required permissions.
                    "updatestatus" => null,

                    _ => null
                };
            }

            // ==================================
            // COMMUNITY FEED
            // ==================================

            if (c == "community")
            {
                return a switch
                {
                    "index" or "details" or
                    "photo" or "engagement" =>
                        PermissionCodes.CommunityView,

                    "toggleconfirmation" or
                    "setconfirmation" =>
                        PermissionCodes.CommunityConfirm,

                    "addcommentajax" or
                    "addcomment" =>
                        PermissionCodes.CommentsCreate,

                    "addreplyajax" =>
                        PermissionCodes.CommentsReply,

                    "editcommentajax" =>
                        PermissionCodes.CommentsEditOwn,

                    "deletecommentajax" =>
                        PermissionCodes.CommentsDeleteOwn,

                    _ => PermissionCodes.CommunityView
                };
            }

            if (c == "issuecomment")
            {
                return a switch
                {
                    "index" =>
                        PermissionCodes.CommentsView,

                    "add" =>
                        PermissionCodes.CommentsCreate,

                    _ => null
                };
            }

            // ==================================
            // CATEGORIES
            // ==================================

            if (c == "category")
            {
                return a switch
                {
                    "index" or "details" =>
                        PermissionCodes.CategoriesView,

                    "create" or "edit" or
                    "deactivate" or "reactivate" =>
                        PermissionCodes.ManageCategories,

                    _ => null
                };
            }

            // ==================================
            // ISSUE REPORTING
            // ==================================

            if (c == "issue")
            {
                return a switch
                {
                    "index" or "details" or
                    "evidence" =>
                        PermissionCodes.IssuesView,

                    "create" =>
                        PermissionCodes.IssuesCreate,

                    "edit" or "archive" =>
                        PermissionCodes.IssuesEditOwn,

                    _ => null
                };
            }

            // ==================================
            // NOTIFICATIONS
            // ==================================

            if (c == "notification")
            {
                return PermissionCodes.NotificationsView;
            }

            // Other controllers continue to use
            // their existing authorization attributes.
            return null;
        }
    }
}
