namespace CivicSense.Web.UI.Models
{
    public class ProfileViewModel
    {
        public string FullName { get; set; } = string.Empty;

        public string Email { get; set; } = string.Empty;

        public string RoleName { get; set; } = string.Empty;

        public string? ProfileImagePath { get; set; }
    }
}