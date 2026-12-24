using SLLM.Core.Configuration;
using SLLM.Core.Interfaces;
using SLLM.Core.Models;
using SLLM.Core.Models.Events;
using SLLM.Core.Models.Gemini;
using SLLM.Core.Tools.Models;
using System.Net.Http.Json;
using System.Net.ServerSentEvents;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.Json.Serialization;
using static SLLM.Core.Interfaces.IToolCallingClient;

namespace SLLM.Core.Clients;

public class GeminiClient : IToolCallingClient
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

    bool IToolCallingClient.SupportsTools => SupportsTools;

    private bool SupportsTools =>
        _options.Models.TryGetValue(_modelId, out var model) && model.Capabilities.Tools;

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

        if (options != null)
        {
            body.GenerationConfig = new GeminiGenerationConfig
            {
                Temperature = options.Temperature,
                TopP = options.TopP,
                MaxOutputTokens = options.MaxOutputTokens
            };
        }

        if (SupportsTools && tools is { Count: > 0 } && execute != null)
        {
            body.Tools =
            [
                new GeminiTool(
                    tools.Select(tool => new GeminiFunctionDeclaration(
                            tool.Name,
                            tool.Description,
                            tool.Parameters))
                        .ToArray())
            ];
        }

        for (int round = 0; ; round++)
        {
            if (round == MaxToolRounds)
                body.Tools = null;

            var pending = body.Tools != null ? new ToolRound() : null;
            if (execute != null)
                yield return new ModelIterationStartedEvent(round + 1);
            await foreach (var llmEvent in StreamAsync(body, pending, cancellationToken))
            {
                if (execute != null && llmEvent is GenerationCompletedEvent completed)
                    yield return new ModelIterationFinishedEvent(completed.Reason);
                if (llmEvent is not GenerationCompletedEvent || pending?.Calls.Count is not > 0)
                    yield return llmEvent;
            }

            if (pending?.Calls.Count is not > 0)
                yield break;

            // Preserve part boundaries, ordering and thought signatures on replay.
            body.Contents.Add(pending.ModelContent);
            var functionResponses = new GeminiContent { Role = "user" };
            foreach (var (call, id) in pending.Calls)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var result = await execute!(call, cancellationToken);
                functionResponses.Parts.Add(new GeminiPart
                {
                    FunctionResponse = new GeminiFunctionResponse(call.Name, id, result)
                });
            }

            body.Contents.Add(functionResponses);
        }
    }

    private async IAsyncEnumerable<LlmEvent> StreamAsync(
        GeminiRequest body,
        ToolRound? pending,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        string url =
            $"{_options.BaseUrl.TrimEnd('/')}/models/{_modelId}" +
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
        bool sawFunctionCall = false;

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
                    pending?.Append(part);
                    sawFunctionCall |= part.FunctionCall != null;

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

        if (finishReason == GenerationFinishReason.Stop && sawFunctionCall)
        {
            pending?.Complete();
            finishReason = GenerationFinishReason.ToolCall;
        }

        yield return new GenerationCompletedEvent(
            finishReason.Value);
    }

    private sealed class ToolRound
    {
        private int _callCount;
        public GeminiContent ModelContent { get; } = new() { Role = "model" };
        public List<(ToolCall Call, string? ProviderId)> Calls { get; } = [];

        public void Append(GeminiPart part)
        {
            if (part.FunctionCall != null && ++_callCount > MaxCallsPerRound)
                throw new IOException("Too many Gemini tool calls in one response.");

            ModelContent.Parts.Add(part);
        }

        public void Complete()
        {
            var ids = new HashSet<string>(StringComparer.Ordinal);
            foreach (var part in ModelContent.Parts)
            {
                if (part.FunctionCall is not { } function)
                    continue;

                var arguments = function.Args?.GetRawText() ?? "{}";
                if (string.IsNullOrWhiteSpace(function.Name) || function.Name.Length > MaxCallCharacters ||
                    arguments.Length > MaxCallCharacters ||
                    (function.Id is { } id &&
                        (string.IsNullOrWhiteSpace(id) || id.Length > MaxCallCharacters || !ids.Add(id))))
                {
                    throw new IOException("Invalid completed Gemini tool call.");
                }

                // Older Gemini models omit the ID; the wire response uses order and name in that case.
                var call = new ToolCall(function.Id ?? $"gemini_call_{Calls.Count}", function.Name, arguments);
                Calls.Add((call, function.Id));
            }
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