using System.Text.Json;
using System.Text.Json.Serialization;
using SLLM.Core.Tools.Models;

namespace SLLM.Core.Models.Gemini;

public class GeminiRequest
{
    public List<GeminiContent> Contents { get; set; } = new();

    public GeminiContent? SystemInstruction { get; set; }

    public GeminiGenerationConfig? GenerationConfig { get; set; }

    [JsonInclude]
    internal GeminiTool[]? Tools { get; set; }
}

public class GeminiContent
{
    public string? Role { get; set; }

    public List<GeminiPart> Parts { get; set; } = new();
}

public class GeminiPart
{
    public string? Text { get; set; }

    public bool? Thought { get; set; }

    public string? ThoughtSignature { get; set; }

    [JsonInclude]
    internal GeminiFunctionCall? FunctionCall { get; set; }

    [JsonInclude]
    internal GeminiFunctionResponse? FunctionResponse { get; set; }

    [JsonExtensionData]
    public Dictionary<string, JsonElement>? AdditionalProperties { get; set; }
}

internal sealed record GeminiTool(GeminiFunctionDeclaration[] FunctionDeclarations);

internal sealed record GeminiFunctionDeclaration(string Name, string Description, JsonElement ParametersJsonSchema);

internal sealed record GeminiFunctionCall(string? Name, string? Id, JsonElement? Args);

internal sealed record GeminiFunctionResponse(string Name, string? Id, ToolResult Response);