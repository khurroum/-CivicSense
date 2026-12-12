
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

        [NotMapped]
        public string StatusName => Status switch
        {
            Pending => "Awaiting Admin Review",
            Assigned => "Provider Assigned",
            Rejected => "Rejected",
            _ => "Unknown"
        };
    }
}
