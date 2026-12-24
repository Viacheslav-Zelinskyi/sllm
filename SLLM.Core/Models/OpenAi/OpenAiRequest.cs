using System.Text.Json;
using System.Text.Json.Serialization;
using SLLM.Core.Tools.Models;

namespace SLLM.Core.Models.OpenAI;

public class OpenAiRequest
{
    public string Model { get; set; } = string.Empty;

    public bool Stream { get; set; } = true;

    public List<OpenAiMessage> Messages { get; set; } = new();

    [JsonInclude]
    [JsonPropertyName("tools")]
    internal OpenAiFunctionTool[]? Tools { get; set; }

    [JsonPropertyName("temperature")]
    public double? Temperature { get; set; }

    [JsonPropertyName("top_p")]
    public double? TopP { get; set; }

    [JsonPropertyName("max_tokens")]
    public int? MaxTokens { get; set; }
}

public class OpenAiMessage
{
    public string Role { get; set; } = string.Empty;

    public string? Content { get; set; } = string.Empty;

    [JsonInclude]
    [JsonPropertyName("tool_calls")]
    internal OpenAiFunctionCall[]? ToolCalls { get; set; }

    [JsonInclude]
    [JsonPropertyName("tool_call_id")]
    internal string? ToolCallId { get; set; }
}

internal sealed record OpenAiFunctionTool(ToolDefinition Function)
{
    public string Type => "function";
}

internal sealed record OpenAiFunctionCall(
    string Id, OpenAiFunctionArguments Function,
    [property: JsonPropertyName("extra_content")] JsonElement? ExtraContent)
{
    public string Type => "function";
}

internal sealed record OpenAiFunctionArguments(string Name, string Arguments);