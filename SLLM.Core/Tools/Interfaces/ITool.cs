using System.Text.Json;
using SLLM.Core.Tools.Models;
using SLLM.Core.Tools.Models;

namespace SLLM.Core.Tools.Interfaces;

public interface ITool
{
    public ToolDefinition Definition { get; }

    Task<ToolResult> ExecuteAsync(
        JsonElement arguments,
        ToolContext context,
        CancellationToken  cancellationToken = default);
}