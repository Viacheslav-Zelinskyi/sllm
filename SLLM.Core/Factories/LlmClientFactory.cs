using SLLM.Core.Clients;
using SLLM.Core.Configuration;
using SLLM.Core.Interfaces;

namespace SLLM.Core.Factories;

public class LlmClientFactory
{
    private readonly HttpClient _httpClient;

    public LlmClientFactory(HttpClient httpClient)
    {
        _httpClient = httpClient;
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

            _ => throw new NotSupportedException(
                $"Provider type '{provider.Type}' is not implemented.")
        };
    }
}