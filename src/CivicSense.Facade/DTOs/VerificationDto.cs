using System.ComponentModel.DataAnnotations;
using CivicSense.Entities;

namespace CivicSense.Facade.DTOs
{
    // The reporter's "Verify completion" form.
    public class VerifyCompletionDto
    {
        [Required(ErrorMessage =
            "Choose whether the work is complete.")]
        public bool? IsComplete { get; set; }

        [Range(1, 5, ErrorMessage =
            "Choose a rating from 1 to 5.")]
        public int Rating { get; set; }

        [StringLength(IssueVerification.MaxTextLength,
            ErrorMessage =
                "The comment can have at most 1000 characters.")]
        public string? Comment { get; set; }
    }

    public class VerificationRoundDto
    {
        public int Round { get; set; }
        public bool IsComplete { get; set; }
        public int Rating { get; set; }
        public string? Comment { get; set; }
        public DateTime CreatedAt { get; set; }

        // ID for the picture link, or null without a picture.
        public int? PhotoId { get; set; }

        public byte? AdminDecision { get; set; }
        public string? AdminNote { get; set; }
        public DateTime? DecidedAt { get; set; }
    }

    public class IssueVerificationDto
    {
        public int IssueId { get; set; }
        public VerificationState State { get; set; }

        // Private issues only: the ID of the service need, where
        // an administrator decides.
        public int? PrivateNeedId { get; set; }

        public bool IsPrivate => PrivateNeedId.HasValue;

        // More work is needed and no provider is assigned yet.
        public bool NeedsProvider { get; set; }

        public string StateLabel =>
            VerificationRules.LabelOf(State);

        // True only for the reporter, when it is their turn.
        public bool CanVerify { get; set; }

        // True only for an administrator, when it is their turn.
        public bool CanDecide { get; set; }

        // Newest first. Empty for people who may not read them.
        public List<VerificationRoundDto> Rounds { get; set; }
            = new();
    }
}
