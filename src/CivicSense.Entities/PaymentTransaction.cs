
using System;
using System.ComponentModel.DataAnnotations;

namespace CivicSense.Entities
{
    public class PaymentTransaction
    {
        public int Id { get; set; }

        public int ServiceRequestId { get; set; }

        public virtual ServiceRequest ServiceRequest
        { get; set; } = null!;

        public decimal Amount { get; set; }

        public string Currency { get; set; } = "BDT";

        public string PaymentMethod { get; set; }
            = string.Empty;

        // For manual payments, this stores the
        // reference provided by the Resident.
        // It is not proof that money was received.
        public string? GatewayTransactionId { get; set; }

        public byte Status { get; set; }
            = PaymentStatusLookup.Pending;

        public DateTime CreatedAt { get; set; }
            = DateTime.UtcNow;

        // Populated only after Admin verification.
        public DateTime? PaidAt { get; set; }

        // Batch K2: audit information.
        // Nullable to preserve historical transactions.
        public int? SubmittedByUserId { get; set; }

        public int? ReviewedByUserId { get; set; }

        public DateTime? ReviewedAt { get; set; }

        [MaxLength(500)]
        public string? ReviewNote { get; set; }

        // Prevent concurrent Admin review from silently
        // overwriting another decision.
        [Timestamp]
        public byte[] RowVersion { get; set; }
            = Array.Empty<byte>();
    }
}
