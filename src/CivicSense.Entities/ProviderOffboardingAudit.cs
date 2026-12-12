
using System;
using System.ComponentModel.DataAnnotations;

namespace CivicSense.Entities
{
    public sealed class ProviderOffboardingAudit
    {
        public int Id { get; set; }

        public int PreviousProviderId { get; set; }

        public int? NewProviderId { get; set; }

        public int? ServiceRequestId { get; set; }

        public int PerformedByUserId { get; set; }

        [Required]
        [StringLength(40)]
        public string Action { get; set; }
            = string.Empty;

        [Required]
        [StringLength(1000)]
        public string Reason { get; set; }
            = string.Empty;

        public DateTime CreatedAt { get; set; }
            = DateTime.UtcNow;
    }
}
