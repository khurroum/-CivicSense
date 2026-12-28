using System;
using System.ComponentModel.DataAnnotations;

namespace CivicSense.Entities
{
    // One round of checking finished work.
    // Staff mark the issue as Resolved, then the reporter
    // says whether the work is really complete.
    // If the reporter says no, an administrator decides.
    public class IssueVerification
    {
        // Administrator decisions.
        public const byte ConfirmedComplete = 1;
        public const byte MoreWorkNeeded = 2;

        public const int MaxTextLength = 1000;

        public int Id { get; set; }

        public int IssueId { get; set; }
        public virtual Issue Issue { get; set; } = null!;

        // 1 for the first check, 2 after more work, and so on.
        public int Round { get; set; }

        // The reporter's answer.
        public int ReporterId { get; set; }
        public virtual User Reporter { get; set; } = null!;

        public bool IsComplete { get; set; }

        public int Rating { get; set; }

        public string? Comment { get; set; }

        // Optional picture that shows what is not complete.
        // Only the stored file name, in the evidence folder.
        public string? PhotoPath { get; set; }

        public DateTime CreatedAt { get; set; }
            = DateTime.UtcNow;

        // The administrator's decision.
        // Only used when the reporter said "not complete".
        public byte? AdminDecision { get; set; }

        public int? DecidedById { get; set; }
        public virtual User? DecidedBy { get; set; }

        public string? AdminNote { get; set; }

        public DateTime? DecidedAt { get; set; }

        [Timestamp]
        public byte[] RowVersion { get; set; }
            = Array.Empty<byte>();
    }

    public enum VerificationState
    {
        // The work is not finished yet.
        None,
        WaitingForReporter,
        WaitingForAdmin,
        Completed
    }

    public static class VerificationRules
    {
        // "latest" is the verification with the highest round.
        public static VerificationState StateOf(
            byte issueType,
            byte issueStatus,
            IssueVerification? latest)
        {
            return StateOf(
                issueType == IssueTypeLookup.PublicCivic &&
                issueStatus == IssueStatusLookup.Resolved,
                latest);
        }

        // "finished": staff resolved the public issue, or the
        // provider completed the work on the private issue.
        public static VerificationState StateOf(
            bool finished,
            IssueVerification? latest)
        {
            if (!finished)
                return VerificationState.None;

            // Never checked, or finished again after more work.
            if (latest == null ||
                latest.AdminDecision ==
                    IssueVerification.MoreWorkNeeded)
            {
                return VerificationState.WaitingForReporter;
            }

            return latest.IsComplete ||
                latest.AdminDecision ==
                    IssueVerification.ConfirmedComplete
                        ? VerificationState.Completed
                        : VerificationState.WaitingForAdmin;
        }

        public static string LabelOf(VerificationState state) =>
            state switch
            {
                VerificationState.WaitingForReporter =>
                    "Awaiting Verification",
                VerificationState.WaitingForAdmin =>
                    "Not Complete - Admin Review",
                VerificationState.Completed => "Completed",
                _ => string.Empty
            };
    }
}
