namespace SLLM.Core.Tools.Models;

public record ToolContext(
    Guid? SessionId,
    Guid? WorkspaceId);