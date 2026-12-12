using Microsoft.Extensions.Options;
using SLLM.Core.Configuration;
using SLLM.Core.Interfaces;
using SLLM.Core.Models;
using SLLM.Core.Models.Events;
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

    public async IAsyncEnumerable<LlmEvent> GetAnswerAsync(
        IReadOnlyList<ChatMessage> messages,
        GenerationOptions? options = null,
        [EnumeratorCancellation]
        CancellationToken cancellationToken = default)
    {
        if (messages.Count == 0)
        {
            yield break;
        }

        var body = BuildRequest(messages);

        if (options != null)
        {
            body.GenerationConfig = new GeminiGenerationConfig
            {
                Temperature = options.Temperature,
                TopP = options.TopP,
                MaxOutputTokens = options.MaxOutputTokens
            };
        }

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

        GenerationFinishReason? finishReason = null;

        GeminiUsageMetadata? usage = null;

        await foreach (var item in parser
            .EnumerateAsync(cancellationToken))
        {
            var result = JsonSerializer
                .Deserialize<GeminiResponse>(
                    item.Data, JsonOptions);

            if (result == null)
            {
                continue;
            }

            if (result.UsageMetadata != null)
            {
                usage = result.UsageMetadata;
            }

            if (!string.IsNullOrEmpty(
                    result.PromptFeedback?.BlockReason))
            {
                finishReason =
                    GenerationFinishReason.ContentFilter;

                break;
            }

            var candidate = result.Candidates?.FirstOrDefault();

            if (candidate == null)
            {
                continue;
            }

            if (candidate.Content?.Parts != null)
            {
                foreach (var part in candidate.Content.Parts)
                {
                    if (string.IsNullOrEmpty(part.Text))
                    {
                        continue;
                    }

                    if (part.Thought == true)
                    {
                        yield return new ReasoningDeltaEvent(
                            part.Text);
                    }
                    else
                    {
                        yield return new TextDeltaEvent(
                            part.Text);
                    }
                }
            }

            if (!string.IsNullOrEmpty(candidate.FinishReason))
            {
                finishReason = candidate.FinishReason switch
                {
                    "STOP" => GenerationFinishReason.Stop,

                    "MAX_TOKENS" =>
                        GenerationFinishReason.Length,

                    "SAFETY" or
                    "RECITATION" or
                    "BLOCKLIST" or
                    "PROHIBITED_CONTENT" or
                    "SPII" =>
                        GenerationFinishReason.ContentFilter,

                    _ => GenerationFinishReason.Unknown
                };
            }
        }

        if (finishReason == null)
        {
            throw new IOException(
                "Gemini stream ended unexpectedly.");
        }

        if (usage != null)
        {
            int? outputTokens = usage.CandidatesTokenCount.HasValue
                ? usage.CandidatesTokenCount.Value +
                    (usage.ThoughtsTokenCount ?? 0)
                : null;

            yield return new UsageEvent(
                InputTokens: usage.PromptTokenCount,
                OutputTokens: outputTokens,
                ReasoningTokens: usage.ThoughtsTokenCount,
                CachedInputTokens: usage.CachedContentTokenCount);
        }

        yield return new GenerationCompletedEvent(
            finishReason.Value);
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