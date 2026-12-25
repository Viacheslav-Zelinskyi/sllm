using System.Text.Json;
using SLLM.Core.Tools.Interfaces;
using SLLM.Core.Tools.Models;
using SLLM.Core.Workspaces;
using SLLM.Core.Workspaces.Models;

namespace SLLM.Core.Tools.BuiltIn;

public abstract class WorkspaceToolBase(
    WorkspaceManager workspaceManager) : ITool
{
    private readonly WorkspaceManager _workspaceManager =
        workspaceManager ?? throw new ArgumentNullException(
            nameof(workspaceManager));

    public abstract ToolDefinition Definition { get; }

    public Task<ToolResult> ExecuteAsync(
        JsonElement arguments,
        ToolContext context,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (context.WorkspaceId is not {} workspaceId)
        {
            return Task.FromResult(ToolResult.Fail(
                "workspace_required",
                "An active workspace is required."));
        }

        var workspace = _workspaceManager.GetWorkspace(workspaceId);

        if (workspace is null)
        {
            return Task.FromResult(ToolResult.Fail(
                "workspace_not_found",
                "The active workspace was not found."));
        }

        if (arguments.ValueKind != JsonValueKind.Object)
        {
            return Task.FromResult(ToolResult.Fail(
                "invalid_arguments",
                "Expected a JSON object."));
        }

        return Task.FromResult(
            ExecuteCore(arguments, workspace, cancellationToken));
    }

    protected abstract ToolResult ExecuteCore(
        JsonElement arguments,
        Workspace workspace,
        CancellationToken cancellationToken);
}