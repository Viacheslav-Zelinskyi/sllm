using System.Text.Json.Serialization;

namespace SLLM.Core.Models.OpenAI;

public class OpenAiModelCatalog
{
    [JsonPropertyName("models")]
    public List<OpenAiModelInfo> Models { get; set; } = [];
}

public class OpenAiModelInfo
{
    [JsonPropertyName("slug")]
    public string Slug { get; set; } = "";

    [JsonPropertyName("display_name")]
    public string DisplayName { get; set; } = "";

    [JsonPropertyName("visibility")]
    public string Visibility { get; set; } = "";

    [JsonPropertyName("context_window")]
    public int? ContextWindow { get; set; }

    [JsonPropertyName("max_context_window")]
    public int? MaxContextWindow { get; set; }

    [JsonPropertyName("supported_in_api")]
    public bool SupportedInApi { get; set; }

    [JsonPropertyName("input_modalities")]
    public List<string> InputModalities { get; set; } = [];

    [JsonPropertyName("default_reasoning_level")]
    public string? DefaultReasoningLevel { get; set; }

    [JsonPropertyName("supported_reasoning_levels")]
    public List<OpenAiReasoningLevel> ReasoningLevels
    { get; set; } = [];
}

public class OpenAiReasoningLevel
{
    [JsonPropertyName("effort")]
    public string Effort { get; set; } = "";

    [JsonPropertyName("description")]
    public string Description { get; set; } = "";
}