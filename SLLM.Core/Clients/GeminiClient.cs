using Microsoft.Extensions.Options;
using SLLM.Core.Configuration;
using SLLM.Core.Interfaces;
using SLLM.Core.Models;
using SLLM.Core.Models.Gemini;
using System.Net.Http.Json;
using System.Net.ServerSentEvents;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace SLLM.Core.Clients;

public class GeminiClient : ILlmClient
{
    private readonly HttpClient _httpClient;
    private readonly ProviderOptions _options;
    private readonly string _modelId;
    private readonly string _apiKey;

    private static readonly JsonSerializerOptions JsonOptions =
        new(JsonSerializerDefaults.Web)
        {
            DefaultIgnoreCondition =
                JsonIgnoreCondition.WhenWritingNull
        };

    public GeminiClient(
    HttpClient httpClient,
    ProviderOptions options,
    string modelId,
    string apiKey)
    {
        _httpClient = httpClient;
        _options = options;
        _modelId = modelId;
        _apiKey = apiKey;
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

        var body = BuildRequest(messages);

        string url =
            $"{_options.BaseUrl}models/{_modelId}" +
            ":streamGenerateContent?alt=sse";

        using var request = new HttpRequestMessage(
            HttpMethod.Post,
            url);

        request.Headers.Add(
            "x-goog-api-key",
            _apiKey);

        request.Content = JsonContent.Create(
            body,
            options: JsonOptions);

        using var response = await _httpClient.SendAsync(
            request,
            HttpCompletionOption.ResponseHeadersRead,
            cancellationToken);

        response.EnsureSuccessStatusCode();

        using var stream = await response.Content
            .ReadAsStreamAsync(cancellationToken);

        var parser = SseParser.Create(stream);

        bool completed = false;

        await foreach (var item in parser
            .EnumerateAsync(cancellationToken))
        {
            var result = JsonSerializer
                .Deserialize<GeminiResponse>(
                    item.Data, JsonOptions);

            if (result?.PromptFeedback?.BlockReason
                is string blockReason)
            {
                throw new InvalidOperationException(
                    $"Prompt blocked: {blockReason}");
            }

            var candidate = result?.Candidates?
                .FirstOrDefault();

            if (candidate == null)
            {
                continue;
            }

            if (candidate.Content?.Parts != null)
            {
                foreach (var part in candidate.Content.Parts)
                {
                    if (!part.Thought &&
                        !string.IsNullOrEmpty(part.Text))
                    {
                        yield return part.Text;
                    }
                }
            }

            if (candidate.FinishReason == "STOP")
            {
                completed = true;
            }
            else if (!string.IsNullOrEmpty(
                candidate.FinishReason))
            {
                throw new InvalidOperationException(
                    $"Generation stopped: {candidate.FinishReason}");
            }
        }

        if (!completed)
        {
            throw new IOException(
                "Gemini stream ended unexpectedly.");
        }
    }

    private static GeminiRequest BuildRequest(
        IReadOnlyList<ChatMessage> messages)
    {
        var request = new GeminiRequest();

        foreach (var message in messages)
        {
            var part = new GeminiPart
            {
                Text = message.Content
            };

            if (message.Role == MessageRole.System)
            {
                request.SystemInstruction ??=
                    new GeminiContent();

                request.SystemInstruction.Parts.Add(part);

                continue;
            }

            string role = message.Role switch
            {
                MessageRole.User => "user",
                MessageRole.Assistant => "model",

                _ => throw new NotSupportedException(
                    $"Unsupported role: {message.Role}")
            };

            request.Contents.Add(new GeminiContent
            {
                Role = role,
                Parts = new List<GeminiPart> { part }
            });
        }

        return request;
    }
}