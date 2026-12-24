using System.Text;
using System.Text.Json;
using SLLM.Core.Tools.Models;
using SLLM.Core.Tools.Models;

namespace SLLM.Core.Tools.Services;

public sealed class ToolExecutor
{
    private const int MaxArgumentsBytes = 16 * 1024;

    private readonly ToolRegistry _registry;

    public ToolExecutor(ToolRegistry registry)
    {
        _registry = registry;
    }

    public async Task<ToolResult> ExecuteAsync(
        ToolCall call,
        ToolContext context,
        IReadOnlySet<string> allowedTools,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (!allowedTools.Contains(call.Name))
        {
            return ToolResult.Fail(
                "tool_not_allowed",
                "The requested tool is not allowed.");
        }

        var tool = _registry.GetTool(call.Name);

        if (tool == null)
        {
            return ToolResult.Fail(
                "tool_not_found",
                "The requested tool was not found.");
        }

        if (Encoding.UTF8.GetByteCount(call.Arguments) >
            MaxArgumentsBytes)
        {
            return ToolResult.Fail(
                "arguments_too_large",
                "Tool arguments exceed the allowed size.");
        }

        JsonDocument document;

        try
        {
            document = JsonDocument.Parse(call.Arguments);
        }
        catch (JsonException)
        {
            return ToolResult.Fail(
                "invalid_arguments",
                "Tool arguments contain invalid JSON.");
        }

        using (document)
        {
            if (document.RootElement.ValueKind !=
                JsonValueKind.Object)
            {
                return ToolResult.Fail(
                    "invalid_arguments",
                    "Tool arguments must be a JSON object.");
            }

            return await tool.ExecuteAsync(
                document.RootElement,
                context,
                cancellationToken);
        }
    }
}