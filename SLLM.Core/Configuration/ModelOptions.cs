using SLLM.Core.Models;

namespace SLLM.Core.Configuration;

public class ModelOptions
{
    public string Name { get; set; } = string.Empty;

    public int? ContextWindow { get; set; }

    public int? MaxContextWindow { get; set; }

    public int? MaxOutputTokens { get; set; }

    public ModelCapabilities Capabilities { get; set; } = new();

    public List<ReasoningEffort> SupportedEfforts { get; set; } = new();

    public ReasoningEffort? DefaultEffort { get; set; }
}