namespace SLLM.Core.Models;

public enum GenerationFinishReason
{
    Unknown,
    Stop,
    Length,
    ToolCall,
    ContentFilter
}