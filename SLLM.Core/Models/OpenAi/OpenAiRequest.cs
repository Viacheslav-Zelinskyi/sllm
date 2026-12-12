using System.Text.Json.Serialization;

namespace SLLM.Core.Models.OpenAI;

public class OpenAiRequest
{
    public string Model { get; set; } = string.Empty;

    public bool Stream { get; set; } = true;

    public List<OpenAiMessage> Messages { get; set; } = new();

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

    public string Content { get; set; } = string.Empty;
}