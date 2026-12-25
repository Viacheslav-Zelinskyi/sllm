using SLLM.Core.Interfaces;
using SLLM.Core.Models;
using SLLM.Core.Models.Events;
using SLLM.Core.Tools.BuiltIn;
using SLLM.Core.Tools.Models;
using SLLM.Core.Tools.Services;
using SLLM.Core.Workspaces;
using System.Runtime.CompilerServices;
using System.Text;
using System.Diagnostics;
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
        new HashSet<string>(StringComparer.Ordinal)
        {
            ReadFileTool.ToolName,
            CreateFileTool.ToolName,
            EditFileTool.ToolName
        };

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
        [EnumeratorCancellation] CancellationToken cancellationToken = default,
        Action<string, bool?>? toolStatus = null,
        Action<ExecutionEvent>? observeExecution = null)
    {
        var client = _modelManager.ActiveClient
                     ?? throw new InvalidOperationException(
                         "No active model selected.");

        var session = _sessionManager.GetSession(sessionId)
                      ?? throw new KeyNotFoundException("Session not found.");
        var userMessage = _sessionManager.AddMessage(
            sessionId,
            Models.MessageRole.User,
            prompt);

        var messages = _sessionManager.GetMessages(sessionId);

        var builder = new StringBuilder();

        bool isIncomplete = true;

        try
        {
            observeExecution?.Invoke(new TurnStartedEvent(sessionId, userMessage.Id));
            await foreach (var llmEvent in GenerateAsync(
                               client,
                               session,
                               messages,
                               options,
                               cancellationToken, toolStatus, observeExecution))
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

                if (llmEvent is ExecutionEvent execution)
                    observeExecution?.Invoke(execution);
                else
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
        ChatSession session,
        IReadOnlyList<ChatMessage> messages,
        GenerationOptions? options,
        CancellationToken cancellationToken,
        Action<string, bool?>? toolStatus,
        Action<ExecutionEvent>? observeExecution)
    {
        if (client is IToolCallingClient { SupportsTools: true } toolClient &&
            OperatingSystem.IsWindows() &&
            _workspaceManager.ActiveWorkspace is { } workspace && workspace.Id == session.WorkspaceId)
        {
            var tools = AllowedTools
                .Select(name => _toolRegistry.GetTool(name))
                .OfType<ITool>()
                .Select(tool => tool.Definition)
                .ToArray();

            if (tools.Length > 0)
            {
                var context = new ToolContext(
                    session.Id,
                    workspace.Id);

                int toolNumber = 0;
                return toolClient.GetAnswerWithToolsAsync(
                    messages,
                    options,
                    tools,
                    async (call, token) =>
                    {
                        string name = AllowedTools.Contains(call.Name) ? call.Name : "unrecognized tool";
                        int number = ++toolNumber;
                        var start = Stopwatch.GetTimestamp();
                        toolStatus?.Invoke(name, null);
                        observeExecution?.Invoke(new ToolExecutionEvent(number, name, ToolExecutionState.Running));
                        try
                        {
                            var result = await _toolExecutor.ExecuteAsync(call, context, AllowedTools, token);
                            toolStatus?.Invoke(name, result.Success);
                            observeExecution?.Invoke(new ToolExecutionEvent(number, name,
                                result.Success ? ToolExecutionState.Succeeded : ToolExecutionState.Failed,
                                Stopwatch.GetElapsedTime(start), result.ErrorCode,
                                !result.Success || name == CreateFileTool.ToolName ? result.Content : null,
                                result.FileChange));
                            return result;
                        }
                        catch (OperationCanceledException) when (token.IsCancellationRequested)
                        {
                            observeExecution?.Invoke(new ToolExecutionEvent(number, name, ToolExecutionState.Cancelled,
                                Stopwatch.GetElapsedTime(start)));
                            throw;
                        }
                        catch
                        {
                            toolStatus?.Invoke(name, false);
                            observeExecution?.Invoke(new ToolExecutionEvent(number, name, ToolExecutionState.Failed,
                                Stopwatch.GetElapsedTime(start), Message: "Tool execution threw an exception."));
                            throw;
                        }
                    },
                    cancellationToken);
            }
        }

        return GenerateSingleAsync();

        async IAsyncEnumerable<LlmEvent> GenerateSingleAsync()
        {
            observeExecution?.Invoke(new ModelIterationStartedEvent(1));
            await foreach (var item in client.GetAnswerAsync(messages, options, cancellationToken))
            {
                if (item is GenerationCompletedEvent completed)
                    observeExecution?.Invoke(new ModelIterationFinishedEvent(completed.Reason));
                yield return item;
            }
        }
    }
}