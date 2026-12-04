using SLLM.Core.Models;

namespace SLLM.Core.Interfaces;

public interface ILlmClient
{
    IAsyncEnumerable<string> GetAnswerAsync(
        IReadOnlyList<ChatMessage> messages,
        CancellationToken cancellationToken = default);
};
