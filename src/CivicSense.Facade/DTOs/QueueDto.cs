namespace CivicSense.Facade.DTOs
{
    // The place of one job in a provider's or staff member's queue.
    public class QueuePlaceDto
    {
        // Service provider ID or staff user ID.
        public int WorkerId { get; set; }

        // Service request ID or issue ID.
        public int JobId { get; set; }

        // The serial number: 1 is served first.
        public int Serial { get; set; }

        public int Total { get; set; }

        // The work on this job has already started.
        public bool Started { get; set; }

        public int Ahead => Serial - 1;
    }
}
