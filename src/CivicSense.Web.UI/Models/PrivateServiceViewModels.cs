
using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Linq;
using CivicSense.Entities;
using CivicSense.Facade.DTOs;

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

        // The resident's check of the finished work.
        public IssueVerificationDto Verification { get; set; }
            = new();

        // Open jobs of each provider, by provider ID.
        public ILookup<int, QueuePlaceDto> Jobs { get; set; }
            = Array.Empty<QueuePlaceDto>()
                .ToLookup(x => x.WorkerId);
    }

    // ==========================================
    // RESIDENT: VIEW PRIVATE ISSUES
    // ==========================================

    public class PrivateIssueSelectionViewModel
    {
        public Issue Issue { get; set; }
            = null!;

        public PrivateServiceNeed? Need { get; set; }

        public VerificationState Verification { get; set; }

        // Serial number, while a provider has open work on it.
        public QueuePlaceDto? Place { get; set; }
    }
}
