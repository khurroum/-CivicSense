
using CivicSense.Facade.DTOs;

namespace CivicSense.Web.UI.Models;

public sealed class CommunityFeedPageViewModel
{
    public CommunityFeedDto Feed { get; set; }
        = new();

    public List<CategoryDto> Categories { get; set; }
        = new();
}
