namespace SLLM.Core.Workspaces.Models;

public sealed class Workspace
{
    public required Guid Id { get; init; }

    public required string Name { get; init; }

    public required string RootPath { get; init; }

    public required WorkspaceKind Kind { get; init; }

    public DateTimeOffset CreatedAt { get; init; } =
        DateTimeOffset.UtcNow;
}