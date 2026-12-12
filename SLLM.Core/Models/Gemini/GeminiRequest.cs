namespace SLLM.Core.Models.Gemini;

public class GeminiRequest
{
    public List<GeminiContent> Contents { get; set; } = new();

    public GeminiContent? SystemInstruction { get; set; }

    public GeminiGenerationConfig? GenerationConfig { get; set; }
}

public class GeminiContent
{
    public string? Role { get; set; }

    public List<GeminiPart> Parts { get; set; } = new();
}

public class GeminiPart
{
    public string? Text { get; set; }

    public bool Thought { get; set; }
}