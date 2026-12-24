using SLLM.Core.Configuration;
using SLLM.Core.Interfaces;
using SLLM.Core.Models;
using SLLM.Core.Models.Events;
using SLLM.Core.Models.OpenAI;
using SLLM.Core.Tools.Models;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Net.ServerSentEvents;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using static SLLM.Core.Interfaces.IToolCallingClient;

namespace SLLM.Core.Clients;

public class OpenAiCompatibleClient : IToolCallingClient
{
    private readonly HttpClient _httpClient;
    private readonly ProviderOptions _options;
    private readonly string _modelId;
    private readonly string? _apiKey;

    private static readonly JsonSerializerOptions JsonOptions =
        new(JsonSerializerDefaults.Web)
        {
            DefaultIgnoreCondition =
                JsonIgnoreCondition.WhenWritingNull
        };

    public OpenAiCompatibleClient(
        HttpClient httpClient,
        ProviderOptions options,
        string modelId,
        string? apiKey)
    {
        _httpClient = httpClient;
        _options = options;
        _modelId = modelId;
        _apiKey = apiKey;
    }

    bool IToolCallingClient.SupportsTools => SupportsTools;

    private bool SupportsTools =>
        _options.Models.TryGetValue(_modelId, out var model) &&
        model.Capabilities.Tools;

    public IAsyncEnumerable<LlmEvent> GetAnswerAsync(
        IReadOnlyList<ChatMessage> messages,
        GenerationOptions? options = null,
        CancellationToken cancellationToken = default) =>
        GenerateAsync(messages, options, null, null, cancellationToken);

    IAsyncEnumerable<LlmEvent> IToolCallingClient.GetAnswerWithToolsAsync(
        IReadOnlyList<ChatMessage> messages,
        GenerationOptions? options,
        IReadOnlyList<ToolDefinition> definitions,
        Func<ToolCall, CancellationToken, Task<ToolResult>> execute,
        CancellationToken cancellationToken) =>
        GenerateAsync(messages, options, definitions, execute, cancellationToken);

    private async IAsyncEnumerable<LlmEvent> GenerateAsync(
        IReadOnlyList<ChatMessage> messages,
        GenerationOptions? options,
        IReadOnlyList<ToolDefinition>? tools,
        Func<ToolCall, CancellationToken, Task<ToolResult>>? execute,
        [EnumeratorCancellation]
        CancellationToken cancellationToken = default)
    {
        if (messages.Count == 0)
        {
            yield break;
        }

        var body = BuildRequest(messages);

        body.Temperature = options?.Temperature;
        body.TopP = options?.TopP;
        body.MaxTokens = options?.MaxOutputTokens;
        
        if (SupportsTools && tools is { Count: > 0 } && execute != null)
        {
            body.Tools = tools
                .Select(tool => new OpenAiFunctionTool(tool))
                .ToArray();
        }

        for (int round = 0; ; round++)
        {
            if (execute != null)
                yield return new ModelIterationStartedEvent(round + 1);
            // The last request lets the model answer without requesting more reads.
            if (round == MaxToolRounds)
            {
                body.Tools = null;
            }

            var pending = body.Tools != null ? new ToolRound() : null;
            await foreach (var llmEvent in StreamAsync(body, pending, cancellationToken))
            {
                if (execute != null && llmEvent is GenerationCompletedEvent completed)
                    yield return new ModelIterationFinishedEvent(completed.Reason);
                if (llmEvent is not GenerationCompletedEvent || pending?.ShouldContinue != true)
                    yield return llmEvent;
            }

            if (pending?.ShouldContinue != true)
            {
                yield break;
            }

            var calls = pending.Complete();
            body.Messages.Add(new OpenAiMessage
            {
                Role = "assistant",
                Content = pending.Text.Length == 0 ? null : pending.Text.ToString(),
                ToolCalls = calls
            });

            foreach (var call in calls)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var result = await execute!(
                    new ToolCall(call.Id, call.Function.Name, call.Function.Arguments), cancellationToken);
                body.Messages.Add(new OpenAiMessage
                {
                    Role = "tool",
                    ToolCallId = call.Id,
                    Content = JsonSerializer.Serialize(result, JsonOptions)
                });
            }
        }
    }

    private async IAsyncEnumerable<LlmEvent> StreamAsync(
        OpenAiRequest body,
        ToolRound? pending,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        string url =
            $"{_options.BaseUrl.TrimEnd('/')}/chat/completions";

        using var request = new HttpRequestMessage(
            HttpMethod.Post, url);

        if (!string.IsNullOrWhiteSpace(_apiKey))
        {
            request.Headers.Authorization =
                new AuthenticationHeaderValue(
                    "Bearer", _apiKey);
        }

        request.Headers.Accept.Add(
            new MediaTypeWithQualityHeaderValue(
                "text/event-stream"));

        request.Content = JsonContent.Create(
            body, options: JsonOptions);

        using var response = await _httpClient.SendAsync(
            request,
            HttpCompletionOption.ResponseHeadersRead,
            cancellationToken);

        if (!response.IsSuccessStatusCode)
        {
            throw new HttpRequestException(
                $"Provider returned HTTP {(int)response.StatusCode}.",
                null,
                response.StatusCode);
        }

        using var stream = await response.Content
            .ReadAsStreamAsync(cancellationToken);

        var parser = SseParser.Create(stream);

        GenerationFinishReason? finishReason = null;

        await foreach (var item in parser
            .EnumerateAsync(cancellationToken))
        {
            if (item.Data.Trim() == "[DONE]")
            {
                break;
            }

            var result = JsonSerializer
                .Deserialize<OpenAiResponse>(
                    item.Data, JsonOptions);

            if (result?.Error != null)
            {
                throw new InvalidOperationException(
                    result.Error.Message
                        ?? "Provider generation failed.");
            }

            if (result?.Usage != null)
            {
                yield return new UsageEvent(
                    InputTokens: result.Usage.PromptTokens,
                    OutputTokens: result.Usage.CompletionTokens,
                    ReasoningTokens: result.Usage
                        .CompletionTokensDetails?.ReasoningTokens,
                    CachedInputTokens: result.Usage
                        .PromptTokensDetails?.CachedTokens);
            }

            var choice = result?.Choices?.FirstOrDefault();

            if (choice == null)
            {
                continue;
            }

            if (!string.IsNullOrEmpty(
                    choice.Delta?.ReasoningContent))
            {
                yield return new ReasoningDeltaEvent(
                    choice.Delta.ReasoningContent);
            }

            if (!string.IsNullOrEmpty(choice.Delta?.Content))
            {
                pending?.Text.Append(choice.Delta.Content);
                yield return new TextDeltaEvent(
                    choice.Delta.Content);
            }

            if (pending != null && choice.Delta?.ToolCalls is { } deltas)
            {
                foreach (var delta in deltas)
                {
                    pending.Append(delta);
                }
            }

            if (!string.IsNullOrEmpty(choice.FinishReason))
            {
                if (pending != null)
                {
                    pending.ShouldContinue = choice.FinishReason == "tool_calls";
                }

                finishReason = choice.FinishReason switch
                {
                    "stop" => GenerationFinishReason.Stop,
                    "length" => GenerationFinishReason.Length,

                    "tool_calls" or "function_call" =>
                        GenerationFinishReason.ToolCall,

                    "content_filter" =>
                        GenerationFinishReason.ContentFilter,

                    _ => GenerationFinishReason.Unknown
                };
            }
        }

        if (finishReason == null)
        {
            throw new IOException(
                "Provider stream ended unexpectedly.");
        }

        yield return new GenerationCompletedEvent(
            finishReason.Value);
    }

    private sealed class ToolRound
    {
        private readonly SortedDictionary<int, CallFragments> _calls = new();
        public StringBuilder Text { get; } = new();
        public bool ShouldContinue { get; set; }

        public void Append(OpenAiToolCallDelta delta)
        {
            if (delta.Index is not int index || index < 0 || index >= MaxCallsPerRound ||
                delta.Type is not (null or "function"))
            {
                throw new IOException("Invalid streamed tool call.");
            }

            if (!_calls.TryGetValue(index, out var call))
            {
                _calls.Add(index, call = new CallFragments());
            }

            AppendBounded(call.Id, delta.Id);
            AppendBounded(call.Name, delta.Function?.Name);
            AppendBounded(call.Arguments, delta.Function?.Arguments);
            if (delta.ExtraContent is { } extra)
            {
                if (extra.ValueKind != JsonValueKind.Object ||
                    extra.GetRawText().Length > MaxCallCharacters)
                {
                    throw new IOException("Invalid streamed tool call metadata.");
                }

                call.ExtraContent = extra;
            }
        }

        public OpenAiFunctionCall[] Complete()
        {
            var calls = _calls.Values.Select(call => new OpenAiFunctionCall(
                call.Id.ToString(),
                new OpenAiFunctionArguments(call.Name.ToString(), call.Arguments.ToString()),
                call.ExtraContent)).ToArray();
            var ids = new HashSet<string>(StringComparer.Ordinal);
            if (calls.Length == 0 || calls.Any(call =>
                    string.IsNullOrWhiteSpace(call.Id) ||
                    string.IsNullOrWhiteSpace(call.Function.Name) || !ids.Add(call.Id)))
            {
                throw new IOException("Provider did not return valid completed tool calls.");
            }

            return calls;
        }

        private static void AppendBounded(StringBuilder builder, string? fragment)
        {
            if (fragment?.Length > MaxCallCharacters - builder.Length)
            {
                throw new IOException("Streamed tool call exceeds the size limit.");
            }

            builder.Append(fragment);
        }

        private sealed class CallFragments
        {
            public StringBuilder Id { get; } = new();
            public StringBuilder Name { get; } = new();
            public StringBuilder Arguments { get; } = new();
            public JsonElement? ExtraContent { get; set; }
        }
    }

    private OpenAiRequest BuildRequest(
        IReadOnlyList<ChatMessage> messages)
    {
        return new OpenAiRequest
        {
            Model = _modelId,
            Stream = true,

            Messages = messages.Select(message =>
                new OpenAiMessage
                {
                    Role = message.Role switch
                    {
                        MessageRole.System => "system",
                        MessageRole.User => "user",
                        MessageRole.Assistant => "assistant",

                        _ => throw new NotSupportedException(
                            $"Unsupported role: {message.Role}")
                    },

                    Content = message.Content
                }).ToList()
        };
    }
}