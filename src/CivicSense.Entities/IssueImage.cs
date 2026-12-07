
using System;

namespace CivicSense.Entities
{
    public class IssueImage
    {
        public int Id { get; set; }

        public int IssueId { get; set; }

        public virtual Issue Issue { get; set; } = null!;

        public int UploadedById { get; set; }

        public virtual User UploadedBy { get; set; } = null!;

        public string FileName { get; set; } = string.Empty;

        public string FilePath { get; set; } = string.Empty;

        public string ContentType { get; set; } = string.Empty;

        public long FileSize { get; set; }

        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

        // Indicates whether this image belongs to the
        // current version of the issue report.
        public bool IsCurrent { get; set; } = true;

        // Indicates whether the image has been withdrawn
        // from the current report by the Resident.
        // The original record remains for audit purposes.
        public bool IsWithdrawn { get; set; } = false;

        // When the image was withdrawn from the report.
        public DateTime? WithdrawnAt { get; set; }

        // Resident who withdrew the image.
        public int? WithdrawnById { get; set; }

        // Tracks the evidence revision.
        // Initial images belong to revision 1.
        public int RevisionNumber { get; set; } = 1;
    }
}
