using SLLM.Cli.Commands;
using SLLM.Cli.Models;
using SLLM.Cli.Rendering;
using SLLM.Core.Models;
using SLLM.Core.Models.Events;
using SLLM.Core.Services;

namespace SLLM.Cli.Application;

public class ConsoleApp
{
    private readonly ChatService _chatService;
    private readonly ConsoleRenderer _consoleRenderer;
    private readonly SessionManager _sessionManager;
    private readonly CommandRouter _commandRouter;
    private readonly CliState _state;
    private readonly ModelManager _modelManager;
    private readonly GenerationRenderer _generationRenderer;
    private readonly GenerationSettingsManager _generationSettings;
    private readonly StatusBarRenderer _statusBarRenderer;

    public ConsoleApp(
        ChatService chatService,
        ConsoleRenderer consoleRenderer,
        SessionManager sessionManager,
        CommandRouter commandRouter,
        CliState state,
        ModelManager modelManager,
        GenerationRenderer generationRenderer,
        GenerationSettingsManager generationSettings,
        StatusBarRenderer statusBarRenderer)
    {
        _chatService = chatService;
        _consoleRenderer = consoleRenderer;
        _sessionManager = sessionManager;
        _commandRouter = commandRouter;
        _state = state;
        _modelManager = modelManager;
        _generationRenderer = generationRenderer;
        _generationSettings = generationSettings;
        _statusBarRenderer = statusBarRenderer;
    }

    public async Task RunAsync()
    {
        _consoleRenderer.WriteMessage(
            "SLLM | Type /help for available commands.");

        while (_state.IsRunning)
        {
            _statusBarRenderer.Render();

            var prompt = _consoleRenderer.ReadPrompt();

            if (prompt == null)
            {
                break;
            }

            if (string.IsNullOrWhiteSpace(prompt))
            {
                _consoleRenderer.WriteError(
                    "Prompt cannot be empty.");

                continue;
            }

            if (await _commandRouter.TryExecuteAsync(
                    prompt.TrimStart()))
            {
                continue;
            }

            if (PrepareChat(prompt) is { } sessionId)
                await GenerateAnswerAsync(sessionId, prompt);
        }

        _consoleRenderer.WriteMessage("\nHave a nice day!");
    }

    internal Guid? PrepareChat(string prompt)
    {
        if (_modelManager.ActiveClient == null)
        {
            _consoleRenderer.WriteWarning("No active model. Use /models and /model.");
            return null;
        }

        return _state.ActiveSessionId ??= _sessionManager.CreateSession(
            SessionManager.GenerateTitle(prompt), _state.ActiveWorkspaceId).Id;
    }

    internal IAsyncEnumerable<LlmEvent> StreamChat(Guid sessionId, string prompt, CancellationToken token,
        Action<ExecutionEvent>? observeExecution = null)
        => _chatService.SendMessageAsync(sessionId, prompt, _generationSettings.GetOptions(
            _modelManager.ActiveProviderId!, _modelManager.ActiveModelId!), token, observeExecution: observeExecution);

    private async Task GenerateAnswerAsync(
     Guid sessionId,
     string prompt)
    {
        using var cancellationSource =
            new CancellationTokenSource();

        ConsoleCancelEventHandler cancelHandler = (_, e) =>
        {
            e.Cancel = true;
            cancellationSource.Cancel();
        };

        Console.CancelKeyPress += cancelHandler;

        UsageEvent? lastUsage = null;

        GenerationFinishReason finishReason =
            GenerationFinishReason.Unknown;

        var timer = new GenerationTimer();

        bool hasVisibleOutput = false;

        try
        {
            _generationRenderer.Begin();

            await using var spinner =
                new GenerationSpinner();

            try
            {
                await foreach (var llmEvent in
                    StreamChat(sessionId, prompt, cancellationSource.Token))
                {
                    timer.Observe(llmEvent);

                    bool isVisibleOutput = llmEvent switch
                    {
                        TextDeltaEvent text =>
                            !string.IsNullOrEmpty(text.Text),

                        ReasoningDeltaEvent reasoning =>
                            !string.IsNullOrEmpty(reasoning.Text),

                        _ => false
                    };

                    if (!hasVisibleOutput && isVisibleOutput)
                    {
                        await spinner.StopAsync();

                        hasVisibleOutput = true;
                    }

                    _generationRenderer.Render(llmEvent);

                    switch (llmEvent)
                    {
                        case UsageEvent usage:
                            lastUsage = usage;
                            break;

                        case GenerationCompletedEvent completed:
                            finishReason = completed.Reason;
                            break;
                    }
                }
            }
            finally
            {
                timer.Complete();

                await spinner.StopAsync();

                _generationRenderer.Complete();
            }

            if (lastUsage != null)
            {
                _consoleRenderer.WriteUsage(lastUsage);
            }

            _consoleRenderer.WriteMetrics(
                timer.Complete());

            if (finishReason != GenerationFinishReason.Stop)
            {
                _consoleRenderer.WriteWarning(
                    $"Generation finished: {finishReason}");
            }
        }
        catch (OperationCanceledException)
            when (cancellationSource.IsCancellationRequested)
        {
            _consoleRenderer.WriteWarning(
                "\nOperation was canceled.");

            _consoleRenderer.WriteMetrics(
                timer.Complete());
        }
        catch (Exception exception)
        {
            _consoleRenderer.WriteError(
                $"Generation failed: {exception.Message}");
        }
        finally
        {
            Console.CancelKeyPress -= cancelHandler;
        }
    }
}