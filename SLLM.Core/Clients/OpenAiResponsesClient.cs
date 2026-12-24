using SLLM.Core.Authentication.OpenAI;
using SLLM.Core.Interfaces;
using SLLM.Core.Models;
using SLLM.Core.Models.Events;
using SLLM.Core.Tools.Models;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Net.ServerSentEvents;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.Json.Serialization;
using static SLLM.Core.Interfaces.IToolCallingClient;

namespace SLLM.Core.Clients;

public sealed class OpenAiResponsesClient : IToolCallingClient
{
    private const string Endpoint =
        "https://api.openai.com/v1/responses";

    private readonly HttpClient _httpClient;
    private readonly OpenAiAuthService _authService;
    private readonly string _credentialId;
    private readonly string _modelId;
    private readonly bool _supportsTools;

    private static readonly JsonSerializerOptions ToolJsonOptions = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    public OpenAiResponsesClient(
        HttpClient httpClient,
        OpenAiAuthService authService,
        string credentialId,
        string modelId,
        bool supportsTools = false)
    {
        _httpClient = httpClient;
        _authService = authService;
        _credentialId = credentialId;
        _modelId = modelId;
        _supportsTools = supportsTools;
    }

    bool IToolCallingClient.SupportsTools => _supportsTools;

    public IAsyncEnumerable<LlmEvent> GetAnswerAsync(
        IReadOnlyList<ChatMessage> messages,
        GenerationOptions? options = null,
        CancellationToken cancellationToken = default) =>
        GenerateAsync(messages, options, null, null, cancellationToken);

    IAsyncEnumerable<LlmEvent> IToolCallingClient.GetAnswerWithToolsAsync(
        IReadOnlyList<ChatMessage> messages,
        GenerationOptions? options,
        IReadOnlyList<ToolDefinition> tools,
        Func<ToolCall, CancellationToken, Task<ToolResult>> execute,
        CancellationToken cancellationToken) =>
        GenerateAsync(messages, options, tools, execute, cancellationToken);

    private async IAsyncEnumerable<LlmEvent> GenerateAsync(
        IReadOnlyList<ChatMessage> messages,
        GenerationOptions? options,
        IReadOnlyList<ToolDefinition> tools,
        Func<ToolCall, CancellationToken, Task<ToolResult>>? execute,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        if (messages.Count == 0)
        {
            yield break;
        }

        string accessToken =
            await _authService.GetAccessTokenAsync(
                _credentialId,
                cancellationToken);

        var input = messages.Select<ChatMessage, object>(message => new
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
        }).ToList();

        var body = new Dictionary<string, object>
        {
            ["model"] = _modelId,
            ["input"] = input,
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

        if (_supportsTools && tools is { Count: > 0 } && execute != null)
        {
            body["tools"] = tools.Select(tool => new
            {
                type = "function",
                name = tool.Name,
                description = tool.Description,
                parameters = tool.Parameters,
                strict = true
            }).ToArray();

            body["include"] = new[] { "reasoning.encrypted_content" };
        }

        for (int round = 0;; round++)
        {
            if (round == MaxToolRounds)
                body.Remove("tools");

            var pending = body.ContainsKey("tools") ? new ToolRound() : null;
            if (execute != null)
                yield return new ModelIterationStartedEvent(round + 1);
            await foreach (var llmEvent in StreamAsync(body, accessToken, pending, cancellationToken))
            {
                if (execute != null && llmEvent is GenerationCompletedEvent completed)
                    yield return new ModelIterationFinishedEvent(completed.Reason);
                if (llmEvent is not GenerationCompletedEvent || pending?.Calls.Length is not > 0)
                    yield return llmEvent;
            }

            if (pending?.Calls.Length is not > 0)
                yield break;

            // With store=false the next request must replay the original output items.
            input.AddRange(pending.Output.EnumerateArray().Select(item => (object)item));
            foreach (var call in pending.Calls)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var result = await execute!(call, cancellationToken);
                input.Add(new
                {
                    type = "function_call_output",
                    call_id = call.Id,
                    output = JsonSerializer.Serialize(result, ToolJsonOptions)
                });
            }
        }
    }

    private async IAsyncEnumerable<LlmEvent> StreamAsync(
        Dictionary<string, object> body,
        string accessToken,
        ToolRound? pending,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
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

                    if (reason == GenerationFinishReason.Stop &&
                        result.TryGetProperty("output", out var output) &&
                        output.ValueKind == JsonValueKind.Array)
                    {
                        var calls = output.EnumerateArray()
                            .Where(item => ReadString(item, "type") == "function_call")
                            .Take(MaxCallsPerRound + 1).ToArray();
                        if (calls.Length > 0)
                        {
                            pending?.Complete(output, calls);
                            reason = GenerationFinishReason.ToolCall;
                        }
                    }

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

    private sealed class ToolRound
    {
        public JsonElement Output { get; private set; }
        public ToolCall[] Calls { get; private set; } = [];

        public void Complete(JsonElement output, JsonElement[] items)
        {
            if (items.Length > MaxCallsPerRound)
                throw new IOException("Too many OpenAI tool calls in one response.");

            var calls = new List<ToolCall>(items.Length);
            var ids = new HashSet<string>(StringComparer.Ordinal);
            foreach (var item in items)
            {
                var id = ReadString(item, "call_id");
                var name = ReadString(item, "name");
                var arguments = ReadString(item, "arguments");
                if (string.IsNullOrWhiteSpace(id) || id.Length > MaxCallCharacters || !ids.Add(id) ||
                    string.IsNullOrWhiteSpace(name) || name.Length > MaxCallCharacters ||
                    arguments == null || arguments.Length > MaxCallCharacters ||
                    ReadString(item, "status") is not (null or "completed"))
                {
                    throw new IOException("Invalid completed OpenAI tool call.");
                }

                calls.Add(new ToolCall(id, name, arguments));
            }

            Output = output.Clone();
            Calls = calls.ToArray();
        }
    }

    private static string? ReadString(JsonElement item, string name) =>
        item.ValueKind == JsonValueKind.Object && item.TryGetProperty(name, out var value) &&
        value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;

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