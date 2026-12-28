
using CivicSense.Entities;
using CivicSense.Facade.DTOs;

namespace CivicSense.Web.UI.Models
{
    public sealed class MyIssuesViewModel
    {
        public List<MyIssueItemViewModel> Reports { get; set; }
            = new();

        public int TotalCount => Reports.Count;

        public int PublicCount => Reports.Count(x => x.IsPublic);

        public int PrivateCount => Reports.Count(x => !x.IsPublic);

        public int PendingApprovalCount => Reports.Count(x =>
            x.IsPublic &&
            x.ModerationStatus ==
                IssueModerationStatusLookup.Pending);

        public int ActiveWorkCount => Reports.Count(x =>
            x.IsPublic &&
            x.ModerationStatus ==
                IssueModerationStatusLookup.Approved &&
            (x.Issue.Status == IssueStatusLookup.Assigned ||
             x.Issue.Status == IssueStatusLookup.InProgress));

        public int ResolvedCount => Reports.Count(x =>
            x.Issue.Status == IssueStatusLookup.Resolved);

        public int NeedsAttentionCount => Reports.Count(x =>
            x.NeedsAttention);
    }

    public sealed class MyIssueItemViewModel
    {
        public IssueDto Issue { get; set; } = new();

        public string CategoryName { get; set; }
            = "Uncategorized";

        public byte? ModerationStatus { get; set; }

        public string? ModerationReason { get; set; }

        public VerificationState Verification { get; set; }

        // Serial number, while somebody has open work on it.
        public QueuePlaceDto? Place { get; set; }

        // Private issue without an available provider.
        public bool WaitingForProvider { get; set; }

        public bool CanVerify =>
            Verification == VerificationState.WaitingForReporter;

        public bool IsPublic =>
            Issue.IssueType == IssueTypeLookup.PublicCivic;

        public bool CanEdit =>
            Issue.Status == IssueStatusLookup.Reported ||
            Issue.Status == IssueStatusLookup.NeedsInformation;

        public bool CanResubmit =>
            IsPublic &&
            CanEdit &&
            ModerationStatus ==
                IssueModerationStatusLookup.Rejected;

        public bool CanArchive =>
            (Issue.Status == IssueStatusLookup.Resolved &&
             Verification !=
                VerificationState.WaitingForAdmin) ||
            Issue.Status == IssueStatusLookup.Rejected ||
            (IsPublic &&
             ModerationStatus ==
                IssueModerationStatusLookup.Rejected);

        public bool NeedsAttention =>
            CanResubmit ||
            CanVerify ||
            Issue.Status == IssueStatusLookup.NeedsInformation;

        public string TypeLabel =>
            IsPublic ? "Public Civic" : "Personal / Private";

        public string ModerationLabel =>
            !IsPublic
                ? "Not applicable"
                : ModerationStatus.HasValue
                    ? IssueModerationStatusLookup.NameOf(
                        ModerationStatus.Value)
                    : "Unavailable";

        public string ModerationClass =>
            !IsPublic ? "mi-neutral" :
            ModerationStatus switch
            {
                IssueModerationStatusLookup.Pending => "mi-amber",
                IssueModerationStatusLookup.Approved => "mi-green",
                IssueModerationStatusLookup.Rejected => "mi-red",
                _ => "mi-neutral"
            };

        public string WorkflowLabel => Issue.Status switch
        {
            // Finished private work.
            _ when !IsPublic &&
                Verification != VerificationState.None =>
                    VerificationRules.LabelOf(Verification),

            IssueStatusLookup.Reported => "Reported",
            IssueStatusLookup.UnderReview => "Under Review",
            IssueStatusLookup.Assigned => "Assigned",
            IssueStatusLookup.InProgress => "In Progress",
            IssueStatusLookup.Resolved =>
                Verification == VerificationState.None
                    ? "Resolved"
                    : VerificationRules.LabelOf(Verification),
            IssueStatusLookup.Rejected => "Rejected",
            IssueStatusLookup.NeedsInformation =>
                "Needs Information",
            IssueStatusLookup.Reopened => "Reopened",
            _ => "Unknown"
        };

        public string WorkflowClass => Issue.Status switch
        {
            _ when !IsPublic &&
                Verification != VerificationState.None =>
                    Verification == VerificationState.Completed
                        ? "mi-green" : "mi-amber",

            IssueStatusLookup.Reported => "mi-neutral",
            IssueStatusLookup.UnderReview => "mi-blue",
            IssueStatusLookup.Assigned => "mi-indigo",
            IssueStatusLookup.InProgress => "mi-cyan",
            IssueStatusLookup.Resolved =>
                Verification is
                    VerificationState.WaitingForReporter or
                    VerificationState.WaitingForAdmin
                        ? "mi-amber" : "mi-green",
            IssueStatusLookup.Rejected => "mi-red",
            IssueStatusLookup.NeedsInformation => "mi-amber",
            IssueStatusLookup.Reopened => "mi-indigo",
            _ => "mi-neutral"
        };

        public string PriorityClass => Issue.Priority switch
        {
            IssuePriorityLookup.Critical => "mi-red",
            IssuePriorityLookup.High => "mi-amber",
            IssuePriorityLookup.Medium => "mi-blue",
            _ => "mi-neutral"
        };

        public string Excerpt
        {
            get
            {
                string text = Issue.Description?.Trim()
                    ?? string.Empty;

                return text.Length <= 160
                    ? text
                    : text.Substring(0, 160).TrimEnd() + "…";
            }
        }
    }
}
