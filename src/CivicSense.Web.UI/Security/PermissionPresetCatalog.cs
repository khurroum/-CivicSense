
using System;
using System.Collections.Generic;
using System.Linq;
using CivicSense.Entities;

namespace CivicSense.Web.UI.Security
{
    public sealed class PermissionPreset
    {
        public string Key { get; init; } = "";

        public string Name { get; init; } = "";

        public string Description { get; init; } = "";

        public byte BaseRole { get; init; }

        public bool CanApply { get; init; } = true;

        public string[] Codes { get; init; }
            = Array.Empty<string>();
    }

    public static class PermissionPresetCatalog
    {
        private static string[] Combine(
            params string[][] groups)
        {
            return groups
                .SelectMany(x => x)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToArray();
        }

        // =====================================
        // 1. RESIDENT
        // =====================================

        private static readonly string[] Resident =
        {
            "Categories.View",

            "Issues.View",
            "Issues.Create",
            "Issues.EditOwn",

            "Community.View",
            "Community.Share",
            "Community.Confirm",

            "Comments.View",
            "Comments.Create",
            "Comments.Reply",
            "Comments.EditOwn",
            "Comments.DeleteOwn",

            "Notifications.View",

            "Providers.View",
            "Providers.Apply",

            "Services.Request",
            "Services.ViewOwn",

            "Feedback.Create",
            "Feedback.ViewOwn",

            "Payments.ViewOwn"
        };

        // =====================================
        // 2. SERVICE PROVIDER
        // =====================================

        private static readonly string[] Provider =
            Combine(
                Resident,
                new[]
                {
                    "Providers.ManageOwn",
                    "Services.Process"
                });

        // =====================================
        // 3. STAFF
        // =====================================

        private static readonly string[] Staff =
        {
            "Categories.View",

            "Issues.View",
            "Issues.UpdateStatus",

            "Community.View",
            "Comments.View",

            "Notifications.View",

            "AI.View",
            "AI.Analyze",

            "Reports.View"
        };

        // =====================================
        // 4. MAINTENANCE WORKER
        // =====================================

        private static readonly string[] Maintenance =
        {
            "Categories.View",

            "Issues.View",
            "Issues.UpdateStatus",

            "Notifications.View"
        };

        // =====================================
        // 5. COMMUNITY MODERATOR
        // =====================================

        private static readonly string[] CommunityModerator =
        {
            "Categories.View",

            "Issues.View",

            "Community.View",

            "Comments.View",
            "Comments.Create",
            "Comments.Reply",
            "Comments.EditOwn",
            "Comments.DeleteOwn",
            "Comments.Moderate",

            "Notifications.View",

            "Reports.View"
        };

        // =====================================
        // 6. LIMITED ADMINISTRATOR
        // =====================================

        private static readonly string[] LimitedAdmin =
        {
            "Categories.View",
            "Categories.Manage",

            "Issues.View",
            "Issues.Moderate",
            "Issues.Assign",
            "Issues.UpdateStatus",

            "Community.View",
            "Comments.View",

            "Notifications.View",

            "Providers.View",
            "Providers.Review",
            "Providers.Verify",
            "Providers.Assign",

            "Feedback.Moderate",

            "AI.View",
            "AI.Analyze",

            "Reports.View",
            "Reports.Export"
        };

        // Access.Manage, Permissions.Assign and
        // unrestricted role/user management are
        // intentionally NOT assigned here.
        //
        // Limited Admin remains Staff-based.
        // Controller authorization must separately
        // support permission-based delegation.

        // =====================================
        // 7. FULL ADMINISTRATOR
        // =====================================

        // Full Administrator is displayed as a
        // protected reference profile only.
        //
        // The real built-in Admin role is managed
        // through CivicSense's protected Admin
        // account and role system.
        //
        // It must not be created by bulk-selecting
        // every permission on an ordinary custom role.

        public static IReadOnlyList<PermissionPreset> All
        { get; } = new List<PermissionPreset>
        {
            new()
            {
                Key = "resident",
                Name = "Resident",
                Description =
                    "Own issues, community participation, " +
                    "notifications and private services",
                BaseRole = UserRoleLookup.Resident,
                Codes = Resident
            },

            new()
            {
                Key = "provider",
                Name = "Service Provider",
                Description =
                    "Resident access plus own provider " +
                    "profile and assigned service work",
                BaseRole = UserRoleLookup.Resident,
                Codes = Provider
            },

            new()
            {
                Key = "staff",
                Name = "Staff",
                Description =
                    "Assigned civic issue operations, " +
                    "notifications, AI and reporting",
                BaseRole = UserRoleLookup.Staff,
                Codes = Staff
            },

            new()
            {
                Key = "maintenance",
                Name = "Maintenance Worker",
                Description =
                    "Field work and assigned issue " +
                    "status updates",
                BaseRole = UserRoleLookup.Staff,
                Codes = Maintenance
            },

            new()
            {
                Key = "community-moderator",
                Name = "Community Moderator",
                Description =
                    "Community participation and " +
                    "comment moderation",
                BaseRole = UserRoleLookup.Staff,
                Codes = CommunityModerator
            },

            new()
            {
                Key = "limited-admin",
                Name = "Limited Administrator",
                Description =
                    "Operational review, assignments, " +
                    "categories and reports",
                BaseRole = UserRoleLookup.Staff,
                Codes = LimitedAdmin
            },

            new()
            {
                Key = "full-admin",
                Name = "Full Administrator",
                Description =
                    "Protected built-in administration, " +
                    "including access management",
                BaseRole = UserRoleLookup.Admin,

                // Not applicable to an ordinary
                // custom role or permission group.
                CanApply = false,

                Codes = Array.Empty<string>()
            }
        };

        public static PermissionPreset? Find(
            string? key)
        {
            return All.FirstOrDefault(x =>
                string.Equals(
                    x.Key,
                    key,
                    StringComparison.OrdinalIgnoreCase));
        }
    }
}
