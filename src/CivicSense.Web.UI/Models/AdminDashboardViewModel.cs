
using CivicSense.Entities;
using CivicSense.Facade.DTOs;

namespace CivicSense.Web.UI.Models
{
    public class AdminDashboardViewModel
    {
        public int UserId { get; set; }

        public string FullName { get; set; } = string.Empty;

        public bool CanModerate { get; set; }
        public bool CanManageAccess { get; set; }
        public bool CanManageCategories { get; set; }

        public int TotalPublicIssues { get; set; }
        public int PendingApprovals { get; set; }
        public int NormalReviewQueue { get; set; }
        public int UnderReview { get; set; }
        public int Assigned { get; set; }
        public int InProgress { get; set; }
        public int Resolved { get; set; }
        public int Rejected { get; set; }
        public int ActiveStaff { get; set; }

        public int? RegisteredUsers { get; set; }

        public int UnreadNotifications { get; set; }

        public List<AdminIssueRowViewModel> PendingItems
        { get; set; } = new();

        public List<AdminIssueRowViewModel> ReviewItems
        { get; set; } = new();

        public List<AdminStaffWorkloadViewModel> StaffWorkloads
        { get; set; } = new();

        public List<AdminActivityViewModel> RecentActivity
        { get; set; } = new();

        public List<AdminMonthViewModel> MonthlyTrend
        { get; set; } = new();

        public List<NotificationDto> RecentNotifications
        { get; set; } = new();
    }

    public class AdminIssueRowViewModel
    {
        public int IssueId { get; set; }

        public string Title { get; set; } = string.Empty;

        public string CategoryName { get; set; } = string.Empty;

        public string ReporterName { get; set; } = string.Empty;

        public byte Status { get; set; }

        public byte Priority { get; set; }

        public DateTime CreatedAt { get; set; }

        public string StatusLabel =>
            IssueStatusLookup.NameOf(Status);

        public string PriorityLabel =>
            IssuePriorityLookup.NameOf(Priority);

        public string PriorityClass => Priority switch
        {
            IssuePriorityLookup.Critical => "ad-red",
            IssuePriorityLookup.High => "ad-amber",
            IssuePriorityLookup.Medium => "ad-blue",
            _ => "ad-gray"
        };

        public string StatusClass => Status switch
        {
            IssueStatusLookup.UnderReview => "ad-blue",
            IssueStatusLookup.NeedsInformation => "ad-amber",
            IssueStatusLookup.Reopened => "ad-indigo",
            IssueStatusLookup.Assigned => "ad-indigo",
            IssueStatusLookup.InProgress => "ad-cyan",
            IssueStatusLookup.Resolved => "ad-green",
            IssueStatusLookup.Rejected => "ad-red",
            _ => "ad-gray"
        };
    }

    public class AdminStaffWorkloadViewModel
    {
        public int StaffId { get; set; }

        public string FullName { get; set; } = string.Empty;

        public int ActiveAssignments { get; set; }

        public int InProgress { get; set; }
    }

    public class AdminActivityViewModel
    {
        public int IssueId { get; set; }

        public string IssueTitle { get; set; } = string.Empty;

        public string Description { get; set; } = string.Empty;

        public DateTime OccurredAt { get; set; }

        public string Kind { get; set; } = string.Empty;
    }

    public class AdminMonthViewModel
    {
        public string Label { get; set; } = string.Empty;

        public int Count { get; set; }

        public int HeightPercent { get; set; }
    }
}

