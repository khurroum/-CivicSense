
using CivicSense.Facade.DTOs;

namespace CivicSense.Web.UI.Models;

public sealed class CommunityDetailsPageViewModel
{
    public CommunityIssueDto Issue { get; set; } = new();

    public CommunityEngagementDto Engagement { get; set; } = new();
}
