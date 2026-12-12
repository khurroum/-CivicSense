
namespace CivicSense.Entities
{
    public static class PermissionCodes
    {
        // Existing permissions — do not rename.
        public const string ManageCategories =
            "Categories.Manage";

        public const string ManageAccess =
            "Access.Manage";

        public const string ModerateIssues =
            "Issues.Moderate";

        // Account and administration
        public const string UsersView =
            "Users.View";
        public const string UsersEdit =
            "Users.Edit";
        public const string RolesView =
            "Roles.View";
        public const string RolesManage =
            "Roles.Manage";
        public const string GroupsManage =
            "Groups.Manage";
        public const string PermissionsAssign =
            "Permissions.Assign";
        public const string AuditView =
            "Audit.View";

        // Categories
        public const string CategoriesView =
            "Categories.View";

        // Civic reports
        public const string IssuesView =
            "Issues.View";
        public const string IssuesCreate =
            "Issues.Create";
        public const string IssuesEditOwn =
            "Issues.EditOwn";
        public const string IssuesViewPrivate =
            "Issues.ViewPrivate";
        public const string IssuesAssign =
            "Issues.Assign";
        public const string IssuesUpdateStatus =
            "Issues.UpdateStatus";

        // Community Feed
        public const string CommunityView =
            "Community.View";
        public const string CommunityShare =
            "Community.Share";
        public const string CommunityConfirm =
            "Community.Confirm";
        public const string CommentsView =
            "Comments.View";
        public const string CommentsCreate =
            "Comments.Create";
        public const string CommentsReply =
            "Comments.Reply";
        public const string CommentsEditOwn =
            "Comments.EditOwn";
        public const string CommentsDeleteOwn =
            "Comments.DeleteOwn";
        public const string CommentsModerate =
            "Comments.Moderate";

        // Notifications
        public const string NotificationsView =
            "Notifications.View";
        public const string NotificationsManage =
            "Notifications.Manage";

        // AI
        public const string AIView =
            "AI.View";
        public const string AIAnalyze =
            "AI.Analyze";
        public const string AIManage =
            "AI.Manage";

        // Service providers
        public const string ProvidersView =
            "Providers.View";
        public const string ProvidersApply =
            "Providers.Apply";
        public const string ProvidersReview =
            "Providers.Review";
        public const string ProvidersVerify =
            "Providers.Verify";
        public const string ProvidersAssign =
            "Providers.Assign";
        public const string ProvidersManageOwn =
            "Providers.ManageOwn";

        // Private service requests
        public const string ServicesRequest =
            "Services.Request";
        public const string ServicesViewOwn =
            "Services.ViewOwn";
        public const string ServicesProcess =
            "Services.Process";
        public const string ServicesManageAll =
            "Services.ManageAll";

        // Feedback
        public const string FeedbackCreate =
            "Feedback.Create";
        public const string FeedbackViewOwn =
            "Feedback.ViewOwn";
        public const string FeedbackModerate =
            "Feedback.Moderate";

        // Payment records
        public const string PaymentsViewOwn =
            "Payments.ViewOwn";
        public const string PaymentsRecord =
            "Payments.Record";
        public const string PaymentsManage =
            "Payments.Manage";

        // Reporting
        public const string ReportsView =
            "Reports.View";
        public const string ReportsExport =
            "Reports.Export";
    }
}
