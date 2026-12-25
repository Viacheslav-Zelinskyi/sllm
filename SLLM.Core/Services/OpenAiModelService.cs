using SLLM.Core.Authentication.OpenAI;
using SLLM.Core.Configuration;
using SLLM.Core.Models;
using SLLM.Core.Models.OpenAI;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;

namespace SLLM.Core.Services;

public sealed class OpenAiModelService
{
    // The account catalog does not document a function-calling flag. Use exact IDs
    // with documented Responses function calling; unknown models remain opt-in.
    private static readonly HashSet<string> FunctionCallingModels = new(StringComparer.Ordinal)
    {
        "gpt-6.3-astra", "gpt-6.2-astra", "gpt-6.2-sol", "gpt-6.1-terra",
        "gpt-6.1-sol", "gpt-6-astra", "gpt-6-sol", "gpt-6-luna", "gpt-5.6-luna"
    };

    private readonly HttpClient _httpClient;
    private readonly OpenAiAuthService _authService;

    public OpenAiModelService(
        HttpClient httpClient,
        OpenAiAuthService authService)
    {
        _httpClient = httpClient;
        _authService = authService;
    }

    public async Task<Dictionary<string, ModelOptions>> GetModelsAsync(
        string credentialId,
        CancellationToken cancellationToken = default)
    {
        string accessToken =
            await _authService.GetAccessTokenAsync(
                credentialId, cancellationToken);

        using var request = new HttpRequestMessage(
            HttpMethod.Get,
            "https://api.openai.com/v1/models");

        request.Headers.Authorization =
            new AuthenticationHeaderValue(
                "Bearer", accessToken);

        using var response = await _httpClient.SendAsync(
            request, cancellationToken);

        response.EnsureSuccessStatusCode();

        var catalog = await response.Content.ReadFromJsonAsync<OpenAiModelCatalog>(
            cancellationToken: cancellationToken);
        var entries = catalog?.Models ?? throw new JsonException("Missing ChatGPT models catalog.");

        var models = new Dictionary<string, ModelOptions>();

        foreach (var model in entries)
        {
            if (model.Visibility != "list" ||
                string.IsNullOrWhiteSpace(model.Slug) ||
                model.Slug.Any(c => char.IsWhiteSpace(c) || char.IsControl(c)))
            {
                continue;
            }

            var efforts = new List<ReasoningEffort>();

            foreach (var level in model.ReasoningLevels ?? [])
            {
                if (Enum.TryParse<ReasoningEffort>(
                    level.Effort, true, out var effort))
                {
                    efforts.Add(effort);
                }
            }

            ReasoningEffort? defaultEffort =
                Enum.TryParse<ReasoningEffort>(
                    model.DefaultReasoningLevel,
                    true,
                    out var parsedEffort)
                    ? parsedEffort
                    : null;

            models.TryAdd(model.Slug, new ModelOptions
            {
                Name = string.IsNullOrWhiteSpace(model.DisplayName) ? model.Slug : model.DisplayName,
                ContextWindow = model.ContextWindow,
                MaxContextWindow = model.MaxContextWindow,

                SupportedEfforts = efforts,
                DefaultEffort = defaultEffort,

                Capabilities = new()
                {
                    Streaming = true,
                    Vision = model.InputModalities?.Contains("image") == true,
                    Tools = FunctionCallingModels.Contains(model.Slug),
                    Thinking = efforts.Count > 0
                }
            });
        }

        return models;
    }
}