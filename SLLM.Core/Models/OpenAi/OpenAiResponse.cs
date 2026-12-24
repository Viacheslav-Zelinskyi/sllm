using System.Text.Json;
using System.Text.Json.Serialization;

namespace SLLM.Core.Models.OpenAI;

public class OpenAiResponse
{
    public List<OpenAiChoice>? Choices { get; set; }

    public OpenAiError? Error { get; set; }

    public OpenAiUsage? Usage { get; set; }
}

public class OpenAiChoice
{
    public OpenAiDelta? Delta { get; set; }

    [JsonPropertyName("finish_reason")]
    public string? FinishReason { get; set; }
}

public class OpenAiDelta
{
    public string? Content { get; set; }

    [JsonPropertyName("reasoning_content")]
    public string? ReasoningContent { get; set; }

    [JsonInclude]
    [JsonPropertyName("tool_calls")]
    internal List<OpenAiToolCallDelta>? ToolCalls { get; set; }
}

internal sealed record OpenAiToolCallDelta(
    int? Index, string? Id, string? Type, OpenAiFunctionDelta? Function,
    [property: JsonPropertyName("extra_content")] JsonElement? ExtraContent);

internal sealed record OpenAiFunctionDelta(string? Name, string? Arguments);

public class OpenAiError
{
    public string? Message { get; set; }
}

public class OpenAiUsage
{
    [JsonPropertyName("prompt_tokens")]
    public int? PromptTokens { get; set; }

    [JsonPropertyName("completion_tokens")]
    public int? CompletionTokens { get; set; }

    [JsonPropertyName("prompt_tokens_details")]
    public OpenAiPromptTokensDetails?
        PromptTokensDetails
    { get; set; }

    [JsonPropertyName("completion_tokens_details")]
    public OpenAiCompletionTokensDetails?
        CompletionTokensDetails
    { get; set; }
}

public class OpenAiPromptTokensDetails
{
    [JsonPropertyName("cached_tokens")]
    public int? CachedTokens { get; set; }
}

public class OpenAiCompletionTokensDetails
{
    [JsonPropertyName("reasoning_tokens")]
    public int? ReasoningTokens { get; set; }
}