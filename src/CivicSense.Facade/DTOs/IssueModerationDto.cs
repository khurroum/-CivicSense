namespace CivicSense.Facade.DTOs
{
    public class IssueModerationQueueItemDto
    {
        public int IssueId { get; set; }

        public string Title { get; set; } = string.Empty;

        public string Description { get; set; } = string.Empty;

        public string Address { get; set; } = string.Empty;

        public string CategoryName { get; set; } = string.Empty;

        public string ReporterName { get; set; } = string.Empty;

        public DateTime SubmittedAt { get; set; }

        public string RowVersion { get; set; } = string.Empty;
    }

    public class MyIssueModerationDto
    {
        public int IssueId { get; set; }

        public string Title { get; set; } = string.Empty;

        public byte Status { get; set; }

        public string StatusName { get; set; } = string.Empty;

        public string? RejectionReason { get; set; }

        public DateTime SubmittedAt { get; set; }
    }
}