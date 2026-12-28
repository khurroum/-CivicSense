namespace CivicSense.Facade.DTOs
{
    public enum WorkResult
    {
        // Not started, in progress, or the resident says it is
        // not complete.
        NotComplete,

        // Finished, but the resident has not checked it yet.
        WaitingForCheck,

        Complete,

        // Cancelled, declined or given to somebody else.
        Ended
    }

    // One job of one staff member or provider.
    public class WorkJobDto
    {
        // The assignment (staff) or the service request (provider).
        public int JobId { get; set; }

        public int PersonId { get; set; }
        public string PersonName { get; set; } = string.Empty;

        // Null when a resident contacted the provider directly.
        public int? IssueId { get; set; }

        // Private issues: opens Private Issue Review.
        public int? PrivateNeedId { get; set; }

        public string Title { get; set; } = string.Empty;
        public string Category { get; set; } = string.Empty;
        public string CreatorName { get; set; } = string.Empty;
        public bool IsArchived { get; set; }

        public DateTime GivenAt { get; set; }
        public string? GivenBy { get; set; }
        public DateTime? FinishedAt { get; set; }

        public WorkResult Result { get; set; }
        public string ResultText { get; set; } = string.Empty;

        // The resident's latest rating of this job.
        public int? Rating { get; set; }
        public string? Comment { get; set; }

        public int TimesSentBack { get; set; }
    }

    public class WorkPersonDto
    {
        public int Id { get; set; }
        public string Name { get; set; } = string.Empty;

        // Providers: service type and area.
        public string? About { get; set; }

        public string Email { get; set; } = string.Empty;
        public string? Phone { get; set; }

        // False: this person can no longer get work.
        public bool IsActive { get; set; }

        // Oldest first.
        public List<WorkJobDto> Jobs { get; set; } = new();

        public int Count(WorkResult result) =>
            Jobs.Count(x => x.Result == result);

        public double? AverageRating =>
            Jobs.Average(x => (double?)x.Rating);
    }
}
