
using CivicSense.Entities;
using CivicSense.Facade.DTOs;

namespace CivicSense.Web.UI.Models
{
    public class ResidentDashboardViewModel
    {
        public int UserId { get; set; }

        public string FullName { get; set; } = string.Empty;

        public string? ProfileImagePath { get; set; }

        public int TotalReports { get; set; }

        public int PendingApproval { get; set; }

        public int UnderReview { get; set; }

        public int ActiveWork { get; set; }

        public int Resolved { get; set; }

        public int Rejected { get; set; }

        public int PublicReports { get; set; }

        public int PrivateReports { get; set; }

        public int UnreadNotifications { get; set; }

        public List<ResidentDashboardIssueViewModel> RecentReports
        { get; set; } = new();

        public List<MyIssueModerationDto> ApprovalUpdates
        { get; set; } = new();

        public List<NotificationDto> RecentNotifications
        { get; set; } = new();
    }

    public class ResidentDashboardIssueViewModel
    {
        public int Id { get; set; }

        public string Title { get; set; } = string.Empty;

        public string CategoryName { get; set; } = string.Empty;

        public string Address { get; set; } = string.Empty;

        public byte IssueType { get; set; }

        public byte WorkflowStatus { get; set; }

        public byte Priority { get; set; }

        public byte? ModerationStatus { get; set; }

        public DateTime CreatedAt { get; set; }

        public bool IsPublic =>
            IssueType == IssueTypeLookup.PublicCivic;

        public bool CanEdit =>
            WorkflowStatus == IssueStatusLookup.Reported ||
            WorkflowStatus == IssueStatusLookup.NeedsInformation;

        public bool CanResubmit =>
            IsPublic &&
            CanEdit &&
            ModerationStatus == IssueModerationStatusLookup.Rejected;

        public string TypeLabel =>
            IssueType == IssueTypeLookup.PublicCivic
                ? "Public Civic"
                : "Personal / Private";

        public string ModerationLabel
        {
            get
            {
                if (!IsPublic)
                    return "Not applicable";

                if (!ModerationStatus.HasValue)
                    return "Unavailable";

                return IssueModerationStatusLookup
                    .NameOf(ModerationStatus.Value);
            }
        }

        public string WorkflowLabel => WorkflowStatus switch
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

        public string ModerationBadgeClass
        {
            get
            {
                if (!IsPublic)
                    return "rd-badge-neutral";

                return ModerationStatus switch
                {
                    IssueModerationStatusLookup.Pending =>
                        "rd-badge-amber",

                    IssueModerationStatusLookup.Approved =>
                        "rd-badge-green",

                    IssueModerationStatusLookup.Rejected =>
                        "rd-badge-red",

                    _ => "rd-badge-neutral"
                };
            }
        }

        public string WorkflowBadgeClass => WorkflowStatus switch
        {
            IssueStatusLookup.UnderReview => "rd-badge-blue",
            IssueStatusLookup.Assigned => "rd-badge-indigo",
            IssueStatusLookup.InProgress => "rd-badge-cyan",
            IssueStatusLookup.Resolved => "rd-badge-green",
            IssueStatusLookup.Rejected => "rd-badge-red",
            IssueStatusLookup.NeedsInformation => "rd-badge-amber",
            _ => "rd-badge-neutral"
        };
    }
}
