namespace SLLM.Core.Models.Events;

// Observations for consumers of the stream, never part of provider history.
public abstract record ExecutionEvent : LlmEvent;

public sealed record TurnStartedEvent(Guid SessionId, Guid UserMessageId) : ExecutionEvent;

public sealed record ModelIterationStartedEvent(int Number) : ExecutionEvent;

public sealed record ModelIterationFinishedEvent(GenerationFinishReason Reason) : ExecutionEvent;

public enum ToolExecutionState
{
    Running,
    Succeeded,
    Failed,
    Cancelled
}

public sealed record ToolExecutionEvent(
    int Number,
    string Name,
    ToolExecutionState State,
    TimeSpan Duration = default,
    string? ErrorCode = null,
    string? Message = null,
    FileChangeObservation? FileChange = null) : ExecutionEvent;

public enum FileChangeKind
{
    Created,
    Modified,
    Deleted
}

public enum FilePreviewKind
{
    Text,
    Binary,
    Unavailable
}

// Produced by the operation after success. A modification/deletion producer must
// supply verified before/after counts. Rendering such changes also requires
// bounded hunk ranges from the same operation; this contract has no such producer yet.
// No arbitrary file content is carried by this observational contract.
public sealed record FileChangeObservation(
    string RelativePath,
    FileChangeKind Kind,
    FilePreviewKind Preview,
    int? AddedLines,
    int? RemovedLines,
    bool MissingFinalNewline = false,
    IReadOnlyList<string>? AddedContent = null,
    IReadOnlyList<string>? RemovedContent = null);