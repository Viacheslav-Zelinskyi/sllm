using SLLM.Core.Authentication.OpenAI;
using SLLM.Core.Clients;
using SLLM.Core.Configuration;
using SLLM.Core.Interfaces;

namespace SLLM.Core.Factories;

public class LlmClientFactory
{
    private readonly HttpClient _httpClient;
    private readonly OpenAiAuthService _openAiAuthService;

    public LlmClientFactory(HttpClient httpClient,
        OpenAiAuthService openAiAuthService)
    {
        _httpClient = httpClient;
        _openAiAuthService = openAiAuthService;
    }

    public ILlmClient Create(
        ProviderOptions provider,
        string modelId,
        string? apiKey)
    {
        return provider.Type switch
        {
            ProviderType.Gemini => new GeminiClient(
                _httpClient,
                provider,
                modelId,
                apiKey ?? throw new InvalidOperationException(
                    "Gemini API key is not configured.")),

            ProviderType.OpenAICompatible => new OpenAiCompatibleClient(
                _httpClient,
                provider,
                modelId,
                apiKey),

            ProviderType.ChatGPT => new OpenAiResponsesClient(
                _httpClient,
                _openAiAuthService,
                provider.CredentialId
                    ?? throw new InvalidOperationException(
                        "ChatGPT authorization is missing."),
                modelId,
                provider.Models.TryGetValue(modelId, out var model) && model.Capabilities.Tools),

            _ => throw new NotSupportedException(
                $"Provider type '{provider.Type}' is not implemented.")
        };
    }
}