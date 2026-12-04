using SLLM.Core.Interfaces;
using System.Runtime.CompilerServices;
using System.Text;

namespace SLLM.Core.Services;

public class ChatService
{
    private readonly ModelManager _modelManager;
    private readonly SessionManager _sessionManager;

    public ChatService(ModelManager modelManager, SessionManager sessionManager)
    {
        _modelManager = modelManager;
        _sessionManager = sessionManager;
    }

    public async IAsyncEnumerable<string> SendMessageAsync(Guid sessionId,
        string prompt,
        [EnumeratorCancellation]
        CancellationToken cancellationToken = default)
    {
        var client = _modelManager.ActiveClient
            ?? throw new InvalidOperationException(
                "No active model selected.");

        _sessionManager.AddMessage(
            sessionId,
            Models.MessageRole.User,
            prompt);

        var messages = _sessionManager.GetMessages(sessionId);

        var answer = new StringBuilder();

        bool isIncomplete = true;

        try
        {
            await foreach (var chunk in client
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