namespace SLLM.Core.Tools.Models;

public record ToolResult
{
    public bool Success { get; init; }

    public string Content { get; init; } = "";

    public string? ErrorCode { get; init; }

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