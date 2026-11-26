
using CivicSense.Entities;
using CivicSense.Facade.DTOs;

namespace CivicSense.Web.UI.Models
{
    public sealed class IssueDetailsViewModel
    {
        public IssueDto Issue { get; set; } = new();

        public string CategoryName { get; set; } = "Uncategorized";
        public string ReporterName { get; set; } = "Resident";

        public bool IsOwner { get; set; }
        public bool IsAdmin { get; set; }
        public bool IsStaff { get; set; }
        public bool CanModerate { get; set; }

        public byte? ModerationStatus { get; set; }
        public string? ModerationReason { get; set; }
        public DateTime? ModeratedAt { get; set; }
        public DateTime? UpdatedAt { get; set; }
        public DateTime? ResolvedAt { get; set; }

        public string? WorkflowRejectionReason { get; set; }

        public int TotalComments { get; set; }

        public List<CommentDto> RecentComments { get; set; } = new();

        public List<IssueDetailsHistoryItem> RecentWorkflow
        { get; set; } = new();

        public bool IsPublic =>
            Issue.IssueType == IssueTypeLookup.PublicCivic;

        public bool CanEdit =>
            IsOwner &&
            (
                Issue.Status == IssueStatusLookup.Reported ||
                Issue.Status == IssueStatusLookup.NeedsInformation
            );

        public bool CanResubmit =>
            CanEdit &&
            IsPublic &&
            ModerationStatus == IssueModerationStatusLookup.Rejected;

        public bool CanArchive =>
            IsOwner &&
            (
                Issue.Status == IssueStatusLookup.Resolved ||
                Issue.Status == IssueStatusLookup.Rejected ||
                (
                    IsPublic &&
                    ModerationStatus ==
                        IssueModerationStatusLookup.Rejected
                )
            );

        public bool CanStartWork =>
            IsStaff &&
            IsPublic &&
            ModerationStatus == IssueModerationStatusLookup.Approved &&
            Issue.Status == IssueStatusLookup.Assigned;

        public bool CanResolve =>
            IsStaff &&
            IsPublic &&
            ModerationStatus == IssueModerationStatusLookup.Approved &&
            Issue.Status == IssueStatusLookup.InProgress;

        public bool CanViewWorkflowHistory =>
            IsPublic && (IsAdmin || IsStaff);

        public string ModerationLabel =>
            !IsPublic
                ? "Not applicable"
                : ModerationStatus.HasValue
                    ? IssueModerationStatusLookup.NameOf(
                        ModerationStatus.Value)
                    : "Unavailable";

        public string ModerationBadgeClass =>
            !IsPublic ? "id-badge-neutral" :
            ModerationStatus switch
            {
                IssueModerationStatusLookup.Pending =>
                    "id-badge-amber",
                IssueModerationStatusLookup.Approved =>
                    "id-badge-green",
                IssueModerationStatusLookup.Rejected =>
                    "id-badge-red",
                _ => "id-badge-neutral"
            };

        public string WorkflowLabel => Issue.Status switch
        {
            IssueStatusLookup.Reported => "Reported",
            IssueStatusLookup.UnderReview => "Under Review",
            IssueStatusLookup.Assigned => "Assigned",
            IssueStatusLookup.InProgress => "In Progress",
            IssueStatusLookup.Resolved => "Resolved",
            IssueStatusLookup.Rejected => "Rejected",
            IssueStatusLookup.NeedsInformation =>
                "Needs Information",
            IssueStatusLookup.Reopened => "Reopened",
            _ => "Unknown"
        };

        public string WorkflowBadgeClass => Issue.Status switch
        {
            IssueStatusLookup.UnderReview => "id-badge-blue",
            IssueStatusLookup.Assigned => "id-badge-indigo",
            IssueStatusLookup.InProgress => "id-badge-cyan",
            IssueStatusLookup.Resolved => "id-badge-green",
            IssueStatusLookup.Rejected => "id-badge-red",
            IssueStatusLookup.NeedsInformation => "id-badge-amber",
            IssueStatusLookup.Reopened => "id-badge-indigo",
            _ => "id-badge-neutral"
        };

        public string PriorityBadgeClass => Issue.Priority switch
        {
            IssuePriorityLookup.Critical => "id-badge-red",
            IssuePriorityLookup.High => "id-badge-amber",
            IssuePriorityLookup.Medium => "id-badge-blue",
            _ => "id-badge-neutral"
        };

        public int ProgressStep => Issue.Status switch
        {
            IssueStatusLookup.Reported => 1,
            IssueStatusLookup.UnderReview => 2,
            IssueStatusLookup.NeedsInformation => 2,
            IssueStatusLookup.Reopened => 2,
            IssueStatusLookup.Assigned => 3,
            IssueStatusLookup.InProgress => 4,
            IssueStatusLookup.Resolved => 5,
            IssueStatusLookup.Rejected => 2,
            _ => 1
        };

        public bool IsWorkflowInterrupted =>
            Issue.Status == IssueStatusLookup.Rejected ||
            Issue.Status == IssueStatusLookup.NeedsInformation ||
            Issue.Status == IssueStatusLookup.Reopened;
    }

    public sealed class IssueDetailsHistoryItem
    {
        public byte Status { get; set; }
        public DateTime ChangedAt { get; set; }

        public string StatusLabel =>
            IssueStatusLookup.NameOf(Status);
    }
}
