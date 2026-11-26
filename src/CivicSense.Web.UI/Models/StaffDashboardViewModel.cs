
using CivicSense.Facade.DTOs;

namespace CivicSense.Web.UI.Models
{
    public class StaffDashboardViewModel
    {
        public int UserId { get; set; }

        public string FullName { get; set; } = "Staff";

        public int ActiveCount { get; set; }

        public int AwaitingStartCount { get; set; }

        public int InProgressCount { get; set; }

        public int ResolvedCount { get; set; }

        public int UrgentCount { get; set; }

        public int UnreadNotifications { get; set; }

        public List<WorkflowAssignmentDto> PriorityAssignments
        { get; set; } = new();

        public List<WorkflowAssignmentDto> CurrentAssignments
        { get; set; } = new();

        public List<WorkflowAssignmentDto> RecentlyResolved
        { get; set; } = new();

        public List<StaffDashboardActivityViewModel> RecentActivity
        { get; set; } = new();

        public List<NotificationDto> RecentNotifications
        { get; set; } = new();
    }

    public class StaffDashboardActivityViewModel
    {
        public int IssueId { get; set; }

        public string IssueTitle { get; set; } = string.Empty;

        public byte NewStatus { get; set; }

        public string ChangedByName { get; set; } = string.Empty;

        public string? Note { get; set; }

        public DateTime ChangedAt { get; set; }
    }
}
