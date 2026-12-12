namespace SLLM.Core.Models.Events;

public sealed record TextDeltaEvent(string Text)
    : LlmEvent;