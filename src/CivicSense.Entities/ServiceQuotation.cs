
using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace CivicSense.Entities
{
    public class ServiceQuotation
    {
        public const byte Proposed = 1;
        public const byte Accepted = 2;
        public const byte Declined = 3;

        public int Id { get; set; }

        public int ServiceRequestId { get; set; }

        public virtual ServiceRequest ServiceRequest
        { get; set; } = null!;

        [Column(TypeName = "decimal(18,2)")]
        public decimal Amount { get; set; }

        [StringLength(1000)]
        public string? Notes { get; set; }

        public byte Status { get; set; } = Proposed;

        public int Revision { get; set; } = 1;

        public DateTime ProposedAt { get; set; }
            = DateTime.UtcNow;

        public DateTime? RespondedAt { get; set; }

        [Timestamp]
        public byte[] RowVersion { get; set; }
            = Array.Empty<byte>();

        [NotMapped]
        public string StatusName => Status switch
        {
            Proposed => "Awaiting Resident Approval",
            Accepted => "Accepted",
            Declined => "Declined",
            _ => "Unknown"
        };
    }
}
