namespace SLLM.Core.Models.OpenAI;

public class OpenAiRequest
{
    public string Model { get; set; } = string.Empty;

    public bool Stream { get; set; } = true;

    public List<OpenAiMessage> Messages { get; set; } = new();
}

public class OpenAiMessage
{
    public string Role { get; set; } = string.Empty;

    public string Content { get; set; } = string.Empty;
}