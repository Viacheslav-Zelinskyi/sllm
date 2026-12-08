using SLLM.Core.Authentication.OpenAI;
using SLLM.Core.Interfaces;
using SLLM.Core.Models;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Net.ServerSentEvents;
using System.Runtime.CompilerServices;
using System.Text.Json;

namespace SLLM.Core.Clients;

public sealed class OpenAiResponsesClient : ILlmClient
{
    private const string Endpoint =
        "https://api.openai.com/v1/responses";

    private readonly HttpClient _httpClient;
    private readonly OpenAiAuthService _authService;
    private readonly string _credentialId;
    private readonly string _modelId;

    public OpenAiResponsesClient(
        HttpClient httpClient,
        OpenAiAuthService authService,
        string credentialId,
        string modelId)
    {
        _httpClient = httpClient;
        _authService = authService;
        _credentialId = credentialId;
        _modelId = modelId;
    }

    public async IAsyncEnumerable<string> GetAnswerAsync(
        IReadOnlyList<ChatMessage> messages,
        [EnumeratorCancellation]
        CancellationToken cancellationToken = default)
    {
        if (messages.Count == 0)
        {
            yield break;
        }

        string accessToken =
            await _authService.GetAccessTokenAsync(
                _credentialId,
                cancellationToken);

        var body = new
        {
            model = _modelId,

            input = messages.Select(message => new
            {
                role = message.Role switch
                {
                    MessageRole.System => "system",
                    MessageRole.User => "user",
                    MessageRole.Assistant => "assistant",

                    _ => throw new NotSupportedException(
                        $"Unsupported role: {message.Role}")
                },

                content = message.Content
            }).ToArray(),

            store = false,
            stream = true
        };

        using var request = new HttpRequestMessage(
            HttpMethod.Post, Endpoint);

        request.Headers.Authorization =
            new AuthenticationHeaderValue(
                "Bearer", accessToken);

        request.Headers.Accept.Add(
            new MediaTypeWithQualityHeaderValue(
                "text/event-stream"));

        request.Content = JsonContent.Create(body);

        using var response = await _httpClient.SendAsync(
            request,
            HttpCompletionOption.ResponseHeadersRead,
            cancellationToken);

        response.EnsureSuccessStatusCode();

        using var stream = await response.Content
            .ReadAsStreamAsync(cancellationToken);

        var parser = SseParser.Create(stream);

        await foreach (var item in parser
            .EnumerateAsync(cancellationToken))
        {
            if (item.Data.Trim() == "[DONE]")
            {
                break;
            }

            using var document =
                JsonDocument.Parse(item.Data);

            var root = document.RootElement;

            if (!root.TryGetProperty("type", out var type))
            {
                continue;
            }

            switch (type.GetString())
            {
                case "response.output_text.delta":

                    if (root.TryGetProperty(
                        "delta", out var delta))
                    {
                        string? text = delta.GetString();

                        if (!string.IsNullOrEmpty(text))
                        {
                            yield return text;
                        }
                    }

                    break;

                case "response.completed":
                    yield break;

                case "response.failed":
                case "response.incomplete":
                case "error":

                    throw new InvalidOperationException(
                        $"OpenAI generation failed: {type.GetString()}");
            }
        }

        throw new IOException(
            "OpenAI stream ended unexpectedly.");
    }
}