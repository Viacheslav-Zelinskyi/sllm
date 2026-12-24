namespace SLLM.Core.Models;

public class ChatSession
{
    public Guid Id { get; set; }

    public string Title { get; set; } = string.Empty;
    public Guid? WorkspaceId { get; set; }

    public DateTime CreatedAt { get; set; }

    public DateTime UpdatedAt { get; set; }
}