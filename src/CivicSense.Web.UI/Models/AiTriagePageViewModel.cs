
using CivicSense.Facade.DTOs;

namespace CivicSense.Web.UI.Models;

public sealed class AiTriagePageViewModel
{
    public IssueDto Issue { get; set; } = new();

    public bool ProviderConfigured { get; set; }

    public List<AiTriageHistoryDto> History
    { get; set; } = new();

    public Dictionary<int, string> CategoryNames
    { get; set; } = new();
}
