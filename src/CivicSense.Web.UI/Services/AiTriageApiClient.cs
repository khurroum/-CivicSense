
using System.Net.Http.Json;
using CivicSense.Facade.DTOs;

namespace CivicSense.Web.UI.Services;

public sealed class AiTriageApiClient
{
    private readonly HttpClient _http;
    private readonly IConfiguration _config;

    public AiTriageApiClient(
        HttpClient http,
        IConfiguration config)
    {
        _http = http;
        _config = config;
    }

    private HttpRequestMessage CreateRequest(
        HttpMethod method,
        string path,
        int actorId,
        HttpContent? content = null)
    {
        string key =
            _config["AiApi:ServiceKey"]
            ?? throw new InvalidOperationException(
                "AI API service key is missing.");

        if (string.IsNullOrWhiteSpace(key))
        {
            throw new InvalidOperationException(
                "AI API service key is empty.");
        }

        var request =
            new HttpRequestMessage(method, path);

        request.Headers.Add(
            "X-CivicSense-Service-Key",
            key);

        request.Headers.Add(
            "X-CivicSense-Actor-Id",
            actorId.ToString());

        request.Content = content;

        return request;
    }

    public async Task<bool> IsConfiguredAsync(
        int actorId,
        CancellationToken ct)
    {
        using var request = CreateRequest(
            HttpMethod.Get,
            "api/ai-triage/status",
            actorId);

        using var response = await _http.SendAsync(
            request, ct);

        response.EnsureSuccessStatusCode();

        var result = await response.Content
            .ReadFromJsonAsync<AiTriageStatusDto>(
                cancellationToken: ct);

        return result?.Configured == true;
    }

    public async Task<List<AiTriageHistoryDto>>
        GetHistoryAsync(
            int issueId,
            int actorId,
            CancellationToken ct)
    {
        using var request = CreateRequest(
            HttpMethod.Get,
            $"api/ai-triage/issues/{issueId}/history",
            actorId);

        using var response = await _http.SendAsync(
            request, ct);

        response.EnsureSuccessStatusCode();

        return await response.Content
            .ReadFromJsonAsync<List<AiTriageHistoryDto>>(
                cancellationToken: ct)
            ?? new List<AiTriageHistoryDto>();
    }

    public async Task GenerateAsync(
        int issueId,
        byte[] rowVersion,
        int actorId,
        CancellationToken ct)
    {
        using var request = CreateRequest(
            HttpMethod.Post,
            $"api/ai-triage/issues/{issueId}/generate",
            actorId,
            JsonContent.Create(
                new AiTriageGenerateRequest
                {
                    RowVersion = rowVersion
                }));

        using var response = await _http.SendAsync(
            request, ct);

        response.EnsureSuccessStatusCode();
    }

    public async Task MarkReviewedAsync(
        int issueId,
        int analysisId,
        int actorId,
        CancellationToken ct)
    {
        using var request = CreateRequest(
            HttpMethod.Post,
            $"api/ai-triage/issues/{issueId}/review/{analysisId}",
            actorId);

        using var response = await _http.SendAsync(
            request, ct);

        response.EnsureSuccessStatusCode();
    }
}
