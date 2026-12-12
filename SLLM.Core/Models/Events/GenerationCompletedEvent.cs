namespace SLLM.Core.Models.Events;

public sealed record GenerationCompletedEvent(
    GenerationFinishReason Reason)
    : LlmEvent;