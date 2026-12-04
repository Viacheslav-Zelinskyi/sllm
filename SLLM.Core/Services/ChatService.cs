using SLLM.Core.Interfaces;
using System.Runtime.CompilerServices;
using System.Text;

namespace SLLM.Core.Services;

public class ChatService
{
    private readonly ILlmClient _llmClient;
    private readonly SessionManager _sessionManager;

    public ChatService(ILlmClient llmClient, SessionManager sessionManager)
    {
        _llmClient = llmClient;
        _sessionManager = sessionManager;
    }

    public async IAsyncEnumerable<string> SendMessageAsync(Guid sessionId,
        string prompt,
        [EnumeratorCancellation]
        CancellationToken cancellationToken = default)
    {
        _sessionManager.AddMessage(
            sessionId,
            Models.MessageRole.User,
            prompt);

        var messages = _sessionManager.GetMessages(sessionId);

        var answer = new StringBuilder();

        bool isIncomplete = true;

        try
        {
            await foreach (var chunk in _llmClient
                .GetAnswerAsync(messages, cancellationToken))
            {
                answer.Append(chunk);

                yield return chunk;
            }

            isIncomplete = false;
        }
        finally
        {
            if (answer.Length > 0)
            {
                _sessionManager.AddMessage(
                    sessionId,
                    Models.MessageRole.Assistant,
                    answer.ToString(),
                    isIncomplete);
            }
        }
    }
}