namespace CivicSense.Entities
{
    public class IssueModerationStatusLookup
    {
        public const byte Pending = 0;
        public const byte Approved = 1;
        public const byte Rejected = 2;

        public byte Id { get; set; }

        public string Name { get; set; } = string.Empty;

        public static string NameOf(byte id)
        {
            return id switch
            {
                Pending => "Pending Approval",
                Approved => "Approved",
                Rejected => "Rejected",
                _ => "Unknown"
            };
        }
    }
}