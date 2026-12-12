using SLLM.Core.Authentication.OpenAI;
using SLLM.Core.Interfaces;
using SLLM.Core.Models;
using SLLM.Core.Models.Events;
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

        string accessToken =
            await _authService.GetAccessTokenAsync(
                _credentialId,
                cancellationToken);

        var body = new Dictionary<string, object>
        {
            ["model"] = _modelId,

            ["input"] = messages.Select(message => new
            {
                role = message.Role switch
                {
                    MessageRole.System => "developer",
                    MessageRole.User => "user",
                    MessageRole.Assistant => "assistant",

                    _ => throw new NotSupportedException(
                        $"Unsupported role: {message.Role}")
                },

                content = message.Content
            }).ToArray(),

            ["store"] = false,
            ["stream"] = true
        };

        if (options?.ReasoningEffort is { } effort)
        {
            body["reasoning"] = new
            {
                effort = effort.ToString().ToLowerInvariant(),
                summary = "auto"
            };
        }

        if (options?.Temperature != null ||
            options?.TopP != null ||
            options?.MaxOutputTokens != null)
        {
            throw new NotSupportedException(
                "ChatGPT subscription API does not support " +
                "temperature, top_p or max_output_tokens.");
        }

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

        bool hasReasoningText = false;
        bool pendingReasoningSeparator = false;

        await foreach (var item in parser
            .EnumerateAsync(cancellationToken))
        {
            if (item.Data.Trim() == "[DONE]")
            {
                break;
            }

            using var document = JsonDocument.Parse(item.Data);

            var root = document.RootElement;

            if (!root.TryGetProperty("type", out var type))
            {
                continue;
            }

            switch (type.GetString())
            {
                case "response.output_text.delta":
                case "response.refusal.delta":

                    if (root.TryGetProperty("delta", out var delta))
                    {
                        string? text = delta.GetString();

                        if (!string.IsNullOrEmpty(text))
                        {
                            yield return new TextDeltaEvent(text);
                        }
                    }

                    break;

                case "response.reasoning_summary_part.done":

                    pendingReasoningSeparator = hasReasoningText;

                    break;

                case "response.reasoning_summary_text.delta":

                    if (root.TryGetProperty("delta", out var reasoningDelta))
                    {
                        string? text = reasoningDelta.GetString();

                        if (!string.IsNullOrEmpty(text))
                        {
                            if (pendingReasoningSeparator)
                            {
                                yield return new ReasoningDeltaEvent("\n\n");

                                pendingReasoningSeparator = false;
                            }

                            hasReasoningText = true;

                            yield return new ReasoningDeltaEvent(text);
                        }
                    }

                    break;

                case "response.completed":
                case "response.incomplete":

                    var result = root.GetProperty("response");

                    if (TryReadUsage(result) is { } usage)
                    {
                        yield return usage;
                    }

                    var reason = type.GetString() == "response.completed"
                        ? GenerationFinishReason.Stop
                        : GetIncompleteReason(result);

                    yield return new GenerationCompletedEvent(reason);

                    yield break;

                case "response.failed":
                case "error":

                    throw new InvalidOperationException(
                        $"OpenAI generation failed: {type.GetString()}");
            }
        }

        throw new IOException(
            "OpenAI stream ended unexpectedly.");
    }

    private static GenerationFinishReason GetIncompleteReason(
    JsonElement response)
    {
        if (!response.TryGetProperty(
                "incomplete_details", out var details) ||
            details.ValueKind != JsonValueKind.Object ||
            !details.TryGetProperty("reason", out var reason))
        {
            return GenerationFinishReason.Unknown;
        }

        return reason.GetString() switch
        {
            "max_output_tokens" => GenerationFinishReason.Length,

            "content_filter" =>
                GenerationFinishReason.ContentFilter,

            _ => GenerationFinishReason.Unknown
        };
    }

    private static UsageEvent? TryReadUsage(
    JsonElement response)
    {
        if (!response.TryGetProperty("usage", out var usage) ||
            usage.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        return new UsageEvent(
            InputTokens: ReadInt(usage, "input_tokens"),

            OutputTokens: ReadInt(usage, "output_tokens"),

            ReasoningTokens: usage.TryGetProperty(
                "output_tokens_details", out var outputDetails)
                    ? ReadInt(outputDetails, "reasoning_tokens")
                    : null,

            CachedInputTokens: usage.TryGetProperty(
                "input_tokens_details", out var inputDetails)
                    ? ReadInt(inputDetails, "cached_tokens")
                    : null);
    }

    private static int? ReadInt(
        JsonElement element,
        string propertyName)
    {
        if (element.ValueKind == JsonValueKind.Object &&
            element.TryGetProperty(propertyName, out var property) &&
            property.ValueKind == JsonValueKind.Number &&
            property.TryGetInt32(out int value))
        {
            return value;
        }

        return null;
    }
}