using SLLM.Core.Models;
using SLLM.Core.Models.Events;

namespace SLLM.Core.Interfaces;

public interface ILlmClient
{
    IAsyncEnumerable<LlmEvent> GetAnswerAsync(
        IReadOnlyList<ChatMessage> messages,
        GenerationOptions? options = null,
        CancellationToken cancellationToken = default);
}