
using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;

namespace CivicSense.Entities
{
    public class Issue
    {
        public int Id { get; set; }

        public int ReporterId { get; set; }
        public virtual User Reporter { get; set; } = null!;

        public int CategoryId { get; set; }
        public virtual Category Category { get; set; } = null!;

        public string Title { get; set; } = string.Empty;

        public string Description { get; set; } = string.Empty;

        public string Address { get; set; } = string.Empty;

        public decimal? Latitude { get; set; }

        public decimal? Longitude { get; set; }

        public byte IssueType { get; set; }
            = IssueTypeLookup.PublicCivic;

        public byte Status { get; set; }
            = IssueStatusLookup.Reported;

        public byte Priority { get; set; }
            = IssuePriorityLookup.Medium;

        public byte ModerationStatus { get; set; }
            = IssueModerationStatusLookup.Pending;

        public string? ModerationReason { get; set; }

        public int? ModeratedById { get; set; }

        public DateTime? ModeratedAt { get; set; }

        public bool IsArchived { get; set; } = false;

        public DateTime CreatedAt { get; set; }
            = DateTime.UtcNow;

        public DateTime? UpdatedAt { get; set; }

        public DateTime? ResolvedAt { get; set; }

        [Timestamp]
        public byte[] RowVersion { get; set; }
            = Array.Empty<byte>();

        public virtual ICollection<IssueImage> Images
        { get; set; } = new List<IssueImage>();

        public virtual ICollection<IssueAssignment> Assignments
        { get; set; } = new List<IssueAssignment>();

        public virtual ICollection<IssueStatusHistory> StatusHistories
        { get; set; } = new List<IssueStatusHistory>();

        public virtual ICollection<IssueComment> Comments
        { get; set; } = new List<IssueComment>();

        public virtual ICollection<IssueConfirmation> Confirmations
        { get; set; } = new List<IssueConfirmation>();

        public virtual ICollection<AIAnalysis> AIAnalyses
        { get; set; } = new List<AIAnalysis>();

        public virtual ICollection<Feedback> Feedbacks
        { get; set; } = new List<Feedback>();

        public virtual ICollection<ServiceRequest> ServiceRequests
        { get; set; } = new List<ServiceRequest>();

        public virtual ICollection<IssueModerationAudit> ModerationAudits
        { get; set; } = new List<IssueModerationAudit>();

        // One private-service requirement per private issue.
        // This navigation allows EF Core to discover the
        // new entity without replacing ApplicationDbContext.
        public virtual PrivateServiceNeed? PrivateServiceNeed
        { get; set; }
    }
}
