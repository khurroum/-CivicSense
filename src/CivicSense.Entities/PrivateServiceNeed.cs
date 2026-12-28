
using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace CivicSense.Entities
{
    public class PrivateServiceNeed
    {
        public const byte Pending = 0;
        public const byte Assigned = 1;
        public const byte Rejected = 2;

        // No provider is available yet. The request stays open
        // and the resident is notified later.
        public const byte WaitingForProvider = 3;

        public int Id { get; set; }

        [Required]
        [ForeignKey(nameof(Issue))]
        public int IssueId { get; set; }

        public virtual Issue Issue { get; set; } = null!;

        [Required]
        [StringLength(100)]
        public string RequestedServiceType { get; set; }
            = string.Empty;

        public bool IsCustomType { get; set; }

        public byte Status { get; set; } = Pending;

        public int? AssignedProviderId { get; set; }

        public int? ServiceRequestId { get; set; }

        [StringLength(1000)]
        public string? RejectionReason { get; set; }

        public int? ReviewedById { get; set; }

        public DateTime? ReviewedAt { get; set; }

        public DateTime CreatedAt { get; set; }
            = DateTime.UtcNow;

        [Timestamp]
        public byte[] RowVersion { get; set; }
            = Array.Empty<byte>();

        // An administrator can still assign or reject it.
        [NotMapped]
        public bool IsOpen =>
            Status == Pending || Status == WaitingForProvider;

        [NotMapped]
        public string StatusName => Status switch
        {
            Pending => "Awaiting Admin Review",
            Assigned => "Provider Assigned",
            Rejected => "Rejected",
            WaitingForProvider => "Pending, Notify Later",
            _ => "Unknown"
        };
    }
}
