
using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using CivicSense.Entities;

namespace CivicSense.Web.UI.Models
{
    // ==========================================
    // RESIDENT: SELECT SERVICE PROVIDER TYPE
    // ==========================================

    public class PrivateServiceSelectionViewModel
    {
        public int IssueId { get; set; }

        public string IssueTitle { get; set; }
            = string.Empty;

        [Required(ErrorMessage =
            "Please select a service provider type.")]
        [StringLength(100)]
        public string ServiceType { get; set; }
            = string.Empty;

        [StringLength(100)]
        public string? CustomServiceType { get; set; }

        public List<string> AvailableTypes { get; set; }
            = new List<string>();
    }

    // ==========================================
    // ADMIN: REVIEW PRIVATE SERVICE REQUEST
    // ==========================================

    public class PrivateServiceReviewViewModel
    {
        public PrivateServiceNeed Need { get; set; }
            = null!;

        // Explicit namespace prevents conflict with:
        // Microsoft.Extensions.DependencyInjection.ServiceProvider

        public List<CivicSense.Entities.ServiceProvider>
            MatchingProviders
        { get; set; }
                = new List<CivicSense.Entities.ServiceProvider>();

        public int AvailableProviderCount
            => MatchingProviders.Count;
    }

    // ==========================================
    // RESIDENT: VIEW PRIVATE ISSUES
    // ==========================================

    public class PrivateIssueSelectionViewModel
    {
        public Issue Issue { get; set; }
            = null!;

        public PrivateServiceNeed? Need { get; set; }
    }
}
