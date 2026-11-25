namespace CivicSense.Entities
{
    public class IssueModerationAudit
    {
        public int Id { get; set; }

        public int IssueId { get; set; }

        public Issue Issue { get; set; } = null!;

        public byte? OldStatus { get; set; }

        public byte NewStatus { get; set; }

        public int ChangedById { get; set; }

        public string? Note { get; set; }

        public DateTime ChangedAt { get; set; }
            = DateTime.UtcNow;
    }
}