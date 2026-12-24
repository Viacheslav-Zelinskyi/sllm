using System.Text.Json;

namespace SLLM.Core.Tools.Models;

public sealed record ToolDefinition(
    string Name,
    string Description,
    JsonElement Parameters);