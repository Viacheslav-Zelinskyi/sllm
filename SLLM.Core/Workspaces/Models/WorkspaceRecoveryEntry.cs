namespace SLLM.Core.Workspaces.Models;

public sealed record WorkspaceRecoveryEntry(
    Guid? WorkspaceId,
    string RootPath,
    WorkspaceRecoveryStatus Status,
    string? Reason = null);