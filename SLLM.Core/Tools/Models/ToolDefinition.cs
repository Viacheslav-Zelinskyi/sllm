using System.Text.Json;

namespace SLLM.Core.Tool.Models;

public sealed record ToolDefinition(
    string Name,
    string Description,
    JsonElement Parameters);