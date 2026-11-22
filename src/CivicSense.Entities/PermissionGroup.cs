namespace CivicSense.Entities
{
    public class PermissionGroup
    {
        public int Id { get; set; }

        public string Name { get; set; } = string.Empty;

        public string? Tag { get; set; }

        // Built-in Resident, Staff or Admin role.
        public byte? DefaultRoleId { get; set; }

        // Custom role based on an account classification.
        public byte? CustomRoleBaseId { get; set; }

        public bool IsActive { get; set; } = true;
    }
}