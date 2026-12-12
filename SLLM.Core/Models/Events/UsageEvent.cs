namespace SLLM.Core.Models.Events;

public sealed record UsageEvent(
    int? InputTokens,
    int? OutputTokens,
    int? ReasoningTokens,
    int? CachedInputTokens)
    : LlmEvent;