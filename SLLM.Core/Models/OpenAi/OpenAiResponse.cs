using System.Text.Json.Serialization;

namespace SLLM.Core.Models.OpenAI;

public class OpenAiResponse
{
    public List<OpenAiChoice>? Choices { get; set; }

    public OpenAiError? Error { get; set; }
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
}

public class OpenAiError
{
    public string? Message { get; set; }
}