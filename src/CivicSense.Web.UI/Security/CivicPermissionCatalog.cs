
using CivicSense.DataAccess;
using CivicSense.Entities;
using Microsoft.EntityFrameworkCore;

namespace CivicSense.Web.UI.Security;

public static class CivicPermissionCatalog
{
    public sealed record Entry(
        string Code,
        string Label,
        bool Resident,
        bool Staff,
        bool Admin);

    private static Entry Define(
        string code,
        string label,
        bool resident = false,
        bool staff = false,
        bool admin = true)
        => new(code, label, resident, staff, admin);

    public static readonly IReadOnlyList<Entry> Entries =
        new List<Entry>
        {
            // Accounts and administration
            Define(PermissionCodes.UsersView,
                "View registered users"),
            Define(PermissionCodes.UsersEdit,
                "Edit registered users"),
            Define(PermissionCodes.RolesView,
                "View roles"),
            Define(PermissionCodes.RolesManage,
                "Manage roles"),
            Define(PermissionCodes.GroupsManage,
                "Manage permission groups"),
            Define(PermissionCodes.PermissionsAssign,
                "Assign user permissions"),
            Define(PermissionCodes.AuditView,
                "View administrative audit records"),

            // Existing protected functions
            Define(PermissionCodes.ManageAccess,
                "Manage access control"),
            Define(PermissionCodes.ManageCategories,
                "Manage categories"),
            Define(PermissionCodes.ModerateIssues,
                "Moderate submitted issues"),

            // Categories
            Define(PermissionCodes.CategoriesView,
                "View issue categories",
                resident: true, staff: true),

            // Issues
            Define(PermissionCodes.IssuesView,
                "View permitted civic issues",
                resident: true, staff: true),
            Define(PermissionCodes.IssuesCreate,
                "Create issues",
                resident: true),
            Define(PermissionCodes.IssuesEditOwn,
                "Edit own issues",
                resident: true),
            Define(PermissionCodes.IssuesViewPrivate,
                "View own private issues",
                resident: true),
            Define(PermissionCodes.IssuesAssign,
                "Assign issues to staff"),
            Define(PermissionCodes.IssuesUpdateStatus,
                "Update assigned issue status",
                staff: true),

            // Community
            Define(PermissionCodes.CommunityView,
                "View Community Feed",
                resident: true, staff: true),
            Define(PermissionCodes.CommunityShare,
                "Share community issue links",
                resident: true, staff: true),
            Define(PermissionCodes.CommunityConfirm,
                "Confirm or withdraw issue confirmation",
                resident: true),
            Define(PermissionCodes.CommentsView,
                "View community comments",
                resident: true, staff: true),
            Define(PermissionCodes.CommentsCreate,
                "Post comments",
                resident: true),
            Define(PermissionCodes.CommentsReply,
                "Reply to comments",
                resident: true),
            Define(PermissionCodes.CommentsEditOwn,
                "Edit own comments",
                resident: true),
            Define(PermissionCodes.CommentsDeleteOwn,
                "Delete own comments",
                resident: true),
            Define(PermissionCodes.CommentsModerate,
                "Moderate community comments"),

            // Notifications
            Define(PermissionCodes.NotificationsView,
                "View own notifications",
                resident: true, staff: true),
            Define(PermissionCodes.NotificationsManage,
                "Manage notification administration"),

            // AI
            Define(PermissionCodes.AIView,
                "View AI analysis",
                staff: true),
            Define(PermissionCodes.AIAnalyze,
                "Run AI analysis",
                staff: true),
            Define(PermissionCodes.AIManage,
                "Manage AI recommendations"),

            // Providers
            Define(PermissionCodes.ProvidersView,
                "View verified provider directory",
                resident: true, staff: true),
            Define(PermissionCodes.ProvidersApply,
                "Apply to become a provider",
                resident: true),
            Define(PermissionCodes.ProvidersReview,
                "Review provider applications"),
            Define(PermissionCodes.ProvidersVerify,
                "Verify provider applications"),
            Define(PermissionCodes.ProvidersAssign,
                "Assign providers to private issues"),
            Define(PermissionCodes.ProvidersManageOwn,
                "Manage own provider profile"),

            // Private services
            Define(PermissionCodes.ServicesRequest,
                "Request private services",
                resident: true),
            Define(PermissionCodes.ServicesViewOwn,
                "View own service requests",
                resident: true),
            Define(PermissionCodes.ServicesProcess,
                "Process assigned service requests"),
            Define(PermissionCodes.ServicesManageAll,
                "Manage all service requests"),

            // Feedback
            Define(PermissionCodes.FeedbackCreate,
                "Submit resolution feedback",
                resident: true),
            Define(PermissionCodes.FeedbackViewOwn,
                "View own feedback",
                resident: true),
            Define(PermissionCodes.FeedbackModerate,
                "Moderate feedback"),

            // Payments
            Define(PermissionCodes.PaymentsViewOwn,
                "View own payment records",
                resident: true),
            Define(PermissionCodes.PaymentsRecord,
                "Record authorized payments"),
            Define(PermissionCodes.PaymentsManage,
                "Manage payment records"),

            // Reports
            Define(PermissionCodes.ReportsView,
                "View administrative reports",
                staff: true),
            Define(PermissionCodes.ReportsExport,
                "Export administrative reports")
        };

    public static async Task SeedAsync(
        ApplicationDbContext db,
        CancellationToken cancellationToken = default)
    {
        // Important:
        // Existing permissions and group maps are retained.
        // This only adds missing catalogue items and
        // missing default role grants.

        var existingPermissions =
            await db.Permissions.ToListAsync(
                cancellationToken);

        foreach (var entry in Entries)
        {
            if (existingPermissions.Any(x =>
                x.Name == entry.Code))
            {
                continue;
            }

            var permission = new Permission
            {
                Name = entry.Code,
                DisplayText = entry.Label,
                IsActive = true
            };

            db.Permissions.Add(permission);
            existingPermissions.Add(permission);
        }

        await db.SaveChangesAsync(cancellationToken);

        var roles = await db.PermissionGroups
            .Where(x => x.DefaultRoleId.HasValue)
            .ToListAsync(cancellationToken);

        var existingMaps = await db.PermissionGroupMaps
            .ToListAsync(cancellationToken);

        foreach (var entry in Entries)
        {
            var permission = existingPermissions
                .First(x => x.Name == entry.Code);

            foreach (var group in roles)
            {
                bool defaultGrant =
                    (group.DefaultRoleId ==
                        UserRoleLookup.Resident &&
                        entry.Resident)
                    ||
                    (group.DefaultRoleId ==
                        UserRoleLookup.Staff &&
                        entry.Staff)
                    ||
                    (group.DefaultRoleId ==
                        UserRoleLookup.Admin &&
                        entry.Admin);

                if (!defaultGrant)
                    continue;

                bool alreadyMapped = existingMaps.Any(x =>
                    x.PermissionGroupId == group.Id &&
                    x.PermissionId == permission.Id);

                if (alreadyMapped)
                    continue;

                var mapping = new PermissionGroupMap
                {
                    PermissionGroupId = group.Id,
                    PermissionId = permission.Id,
                    IsActive = true
                };

                db.PermissionGroupMaps.Add(mapping);
                existingMaps.Add(mapping);
            }
        }

        await db.SaveChangesAsync(cancellationToken);
    }
}
