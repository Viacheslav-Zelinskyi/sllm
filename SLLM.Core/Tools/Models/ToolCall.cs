namespace SLLM.Core.Tools.Models;

public record ToolCall(
    string Id,
    string Name,
    string Arguments);