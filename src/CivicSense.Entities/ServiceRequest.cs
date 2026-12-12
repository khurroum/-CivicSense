
using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;

namespace CivicSense.Entities
{
    public class ServiceRequest
    {
        public int Id { get; set; }

        public int UserId { get; set; }

        public virtual User User { get; set; } = null!;

        public int ServiceProviderId { get; set; }

        public virtual ServiceProvider ServiceProvider
        { get; set; } = null!;

        public int? IssueId { get; set; }

        public virtual Issue? Issue { get; set; }

        public string Description { get; set; }
            = string.Empty;

        public string ServiceAddress { get; set; }
            = string.Empty;

        public DateTime? ScheduledAt { get; set; }

        public decimal? EstimatedCost { get; set; }

        public byte Status { get; set; }
            = ServiceRequestStatusLookup.Pending;

        public DateTime CreatedAt { get; set; }
            = DateTime.UtcNow;

        public DateTime? UpdatedAt { get; set; }

        [Timestamp]
        public byte[] RowVersion { get; set; }
            = Array.Empty<byte>();

        public virtual ICollection<PaymentTransaction> Payments
        { get; set; } = new List<PaymentTransaction>();

        // One quotation record per service request.
        // Declined quotations can be revised.
        public virtual ServiceQuotation? Quotation
        { get; set; }
    }
}
