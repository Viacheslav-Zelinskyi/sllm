using SLLM.Core.Models.Events;

namespace SLLM.Core.Tools.Models;

public record ToolResult
{
    public bool Success { get; init; }

    public string Content { get; init; } = "";

    public string? ErrorCode { get; init; }

    // Internal so provider serialization still sees only the original result fields.
    internal FileChangeObservation? FileChange { get; init; }

    public static ToolResult Ok(string content)
    {
        return new ToolResult()
        {
            Success = true,
            Content = content,
        };
    }

    public static ToolResult Fail(
        string errorCode,
        string message)
    {
        return new ToolResult()
        {
            Success = false,
            ErrorCode = errorCode,
            Content = message
        };
    }
}