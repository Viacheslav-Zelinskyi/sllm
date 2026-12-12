using SLLM.Core.Interfaces;
using SLLM.Core.Models;
using SLLM.Core.Models.Events;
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

    public async IAsyncEnumerable<LlmEvent> SendMessageAsync(Guid sessionId,
        string prompt,
        GenerationOptions? options = null,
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

        var builder = new StringBuilder();

        bool isIncomplete = true;

        try
        {
            await foreach (var llmEvent in client.GetAnswerAsync(
                messages,
                options,
                cancellationToken))
            {
                switch (llmEvent)
                {
                    case TextDeltaEvent text:
                        builder.Append(text.Text);
                        break;
                    case GenerationCompletedEvent completed:
                        isIncomplete =
                            completed.Reason != Models.GenerationFinishReason.Stop;
                        break;
                }

                yield return llmEvent;
            }
        }
        finally
        {
            if (builder.Length > 0)
            {
                _sessionManager.AddMessage(
                    sessionId,
                    Models.MessageRole.Assistant,
                    builder.ToString(),
                    isIncomplete);
            }
        }
    }
}