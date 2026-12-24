using SLLM.Core.Models;
using SLLM.Core.Models.Events;
using SLLM.Core.Tools.Models;

namespace SLLM.Core.Interfaces;

internal interface IToolCallingClient : ILlmClient
{
    const int MaxToolRounds = 4;
    const int MaxCallsPerRound = 8;
    const int MaxCallCharacters = 32 * 1024;

    bool SupportsTools { get; }

    IAsyncEnumerable<LlmEvent> GetAnswerWithToolsAsync(
        IReadOnlyList<ChatMessage> messages,
        GenerationOptions? options,
        IReadOnlyList<ToolDefinition> tools,
        Func<ToolCall, CancellationToken, Task<ToolResult>> execute,
        CancellationToken cancellationToken);
}