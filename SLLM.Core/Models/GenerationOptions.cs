namespace SLLM.Core.Models;

public sealed class GenerationOptions
{
    public ReasoningEffort? ReasoningEffort { get; init; }

    public int? MaxOutputTokens { get; init; }

    public double? Temperature { get; init; }

    public double? TopP { get; init; }
}