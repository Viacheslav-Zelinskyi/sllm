namespace SLLM.Core.Models.Events;

public sealed record ReasoningDeltaEvent(string Text)
    : LlmEvent;