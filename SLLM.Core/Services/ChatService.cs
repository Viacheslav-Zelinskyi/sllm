using SLLM.Core.Interfaces;
using SLLM.Core.Models;
using SLLM.Core.Models.Events;
using SLLM.Core.Tools.BuiltIn;
using SLLM.Core.Tools.Models;
using SLLM.Core.Tools.Services;
using SLLM.Core.Workspaces;
using System.Runtime.CompilerServices;
using System.Text;
using SLLM.Core.Tools.Interfaces;

namespace SLLM.Core.Services;

public class ChatService
{
    private readonly ModelManager _modelManager;
    private readonly SessionManager _sessionManager;
    private readonly WorkspaceManager _workspaceManager;
    private readonly ToolRegistry _toolRegistry;
    private readonly ToolExecutor _toolExecutor;

    private static readonly IReadOnlySet<string> AllowedTools =
        new HashSet<string>(StringComparer.Ordinal) { ReadFileTool.ToolName, CreateFileTool.ToolName };

    public ChatService(
        ModelManager modelManager,
        SessionManager sessionManager,
        WorkspaceManager workspaceManager,
        ToolRegistry toolRegistry,
        ToolExecutor toolExecutor)
    {
        _modelManager = modelManager;
        _sessionManager = sessionManager;
        _workspaceManager = workspaceManager;
        _toolRegistry = toolRegistry;
        _toolExecutor = toolExecutor;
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
            await foreach (var llmEvent in GenerateAsync(
                client,
                sessionId,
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

    private IAsyncEnumerable<LlmEvent> GenerateAsync(
        ILlmClient client,
        Guid sessionId,
        IReadOnlyList<ChatMessage> messages,
        GenerationOptions? options,
        CancellationToken cancellationToken)
    {
        if (client is IToolCallingClient { SupportsTools: true } toolClient &&
            OperatingSystem.IsWindows() &&
            _workspaceManager.ActiveWorkspace is { } workspace)
        {
            var tools = AllowedTools
                .Select(name => _toolRegistry.GetTool(name))
                .OfType<ITool>()
                .Select(tool => tool.Definition)
                .ToArray();

            if (tools.Length > 0)
            {
                var context = new ToolContext(
                    sessionId,
                    workspace.Id);

                return toolClient.GetAnswerWithToolsAsync(
                    messages,
                    options,
                    tools,
                    (call, token) => _toolExecutor.ExecuteAsync(
                        call, context, AllowedTools, token),
                    cancellationToken);
            }
        }

        return client.GetAnswerAsync(
            messages,
            options,
            cancellationToken);
    }
}