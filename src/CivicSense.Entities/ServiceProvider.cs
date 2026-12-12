
using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;

namespace CivicSense.Entities
{
    public class ServiceProvider
    {
        public int Id { get; set; }

        public int UserId { get; set; }

        public virtual User User { get; set; } = null!;

        [Required]
        [StringLength(150)]
        public string BusinessName { get; set; }
            = string.Empty;

        [Required]
        [StringLength(100)]
        public string ServiceType { get; set; }
            = string.Empty;

        [StringLength(2000)]
        public string? Description { get; set; }

        [Required]
        [StringLength(20)]
        public string ContactNumber { get; set; }
            = string.Empty;

        [Required]
        [StringLength(200)]
        public string ServiceArea { get; set; }
            = string.Empty;

        public decimal? StartingPrice { get; set; }

        public bool IsVerified { get; set; } = false;

        public bool IsActive { get; set; } = true;

        public DateTime CreatedAt { get; set; }
            = DateTime.UtcNow;

        // =======================================
        // BATCH H: APPLICATION REVIEW
        // =======================================

        [StringLength(1000)]
        public string? ApplicationRejectionReason
        { get; set; }

        public int? ApplicationReviewedById
        { get; set; }

        public DateTime? ApplicationReviewedAt
        { get; set; }

        // Derived from the actual approval flags.
        // Not stored as a separate database status.
        public string ApplicationStatus
        {
            get
            {
                if (IsVerified)
                    return "Approved";

                if (!string.IsNullOrWhiteSpace(
                    ApplicationRejectionReason))
                {
                    return "Rejected";
                }

                return "Pending Review";
            }
        }

        // =======================================
        // EXISTING NAVIGATION
        // =======================================

        public virtual ICollection<ServiceRequest>
            ServiceRequests
        { get; set; }
                = new List<ServiceRequest>();
    }
}
