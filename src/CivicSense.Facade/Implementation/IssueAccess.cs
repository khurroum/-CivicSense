using CivicSense.DataAccess.Interface;
using CivicSense.Entities;
using System.Linq.Expressions;

namespace CivicSense.Facade.Implementation
{
    internal static class IssueAccess
    {

        internal static readonly Expression<Func<Issue, bool>>
            PublishedFilter = issue =>
                issue.IssueType == IssueTypeLookup.PublicCivic &&
                issue.ModerationStatus ==
                    IssueModerationStatusLookup.Approved &&
                !issue.IsArchived &&
                (
                    issue.Status == IssueStatusLookup.Assigned ||
                    issue.Status == IssueStatusLookup.InProgress ||
                    issue.Status == IssueStatusLookup.Resolved
                );

        private static readonly Func<Issue, bool>
            PublishedEvaluator = PublishedFilter.Compile();

        public static bool IsPublished(Issue issue)
        {
            return PublishedEvaluator(issue);
        }


        public static async Task<Issue> RequireVisibleAsync(
            IIssueRepository issues,
            IUserRepository users,
            IIssueAssignmentRepository assignments,
            int issueId,
            int actorId)
        {
            var user = await FacadeValidation
                .GetActiveUserAsync(users, actorId);

            var issue = await issues.GetByIdAsync(issueId);

            if (issue == null || issue.IsArchived)
            {
                throw new KeyNotFoundException(
                    "Issue not found.");
            }

            // The reporter may view their own issue.
            if (issue.ReporterId == user.Id)
            {
                return issue;
            }

            // Private issues are never visible to others.
            if (issue.IssueType ==
                IssueTypeLookup.PersonalPrivate)
            {
                throw new UnauthorizedAccessException(
                    "You cannot access this private issue.");
            }

            // Administrators may inspect civic reports.
            if (user.Role == UserRoleLookup.Admin)
            {
                return issue;
            }

            // Assigned Staff may access approved issues.
            if (user.Role == UserRoleLookup.Staff &&
                issue.ModerationStatus ==
                    IssueModerationStatusLookup.Approved)
            {
                var assignment = await assignments
                    .GetActiveByIssueAsync(issueId);

                if (assignment?.StaffId == user.Id)
                {
                    return issue;
                }
            }

            // Community visibility still follows
            // the existing publication rules.
            if (IsPublished(issue))
            {
                return issue;
            }

            throw new UnauthorizedAccessException(
                "This issue is not publicly available.");
        }
    }
}