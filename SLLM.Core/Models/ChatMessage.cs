namespace SLLM.Core.Models;

public class ChatMessage
{
    public Guid Id { get; set; }

    public Guid SessionId { get; set; }

    public MessageRole Role { get; set; }

    public string Content { get; set; } = string.Empty;

    public DateTime CreatedAt { get; set; }

    public bool IsIncomplete { get; set; }
}