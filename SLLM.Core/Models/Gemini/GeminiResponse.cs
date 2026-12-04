namespace SLLM.Core.Models.Gemini;

public class GeminiResponse
{
    public List<GeminiCandidate>? Candidates { get; set; }

    public GeminiPromptFeedback? PromptFeedback { get; set; }
}

public class GeminiCandidate
{
    public GeminiContent? Content { get; set; }

    public string? FinishReason { get; set; }
}

public class GeminiPromptFeedback
{
    public string? BlockReason { get; set; }
}