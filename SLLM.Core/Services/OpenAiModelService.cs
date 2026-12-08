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

        var catalog = await response.Content
    .ReadFromJsonAsync<OpenAiModelCatalog>(
        cancellationToken: cancellationToken)
    ?? throw new InvalidOperationException(
        "Invalid OpenAI model catalog.");

        var models = new Dictionary<string, ModelOptions>();

        foreach (var model in catalog.Models)
        {
            if (model.Visibility != "list" ||
                !model.SupportedInApi ||
                string.IsNullOrWhiteSpace(model.Slug))
            {
                continue;
            }

            var efforts = new List<ReasoningEffort>();

            foreach (var level in model.ReasoningLevels)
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
                Name = model.DisplayName,
                ContextWindow = model.ContextWindow,
                MaxContextWindow = model.MaxContextWindow,

                SupportedEfforts = efforts,
                DefaultEffort = defaultEffort,

                Capabilities = new()
                {
                    Streaming = true,
                    Vision = model.InputModalities.Contains("image"),
                    Thinking = efforts.Count > 0
                }
            });
        }

        return models;
    }
}