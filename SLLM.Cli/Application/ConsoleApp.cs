using SLLM.Cli.Commands;
using SLLM.Cli.Models;
using SLLM.Cli.Presentation;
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

    public ConsoleApp(
        ChatService chatService,
        ConsoleRenderer consoleRenderer,
        SessionManager sessionManager,
        CommandRouter commandRouter,
        CliState state,
        ModelManager modelManager)
    {
        _chatService = chatService;
        _consoleRenderer = consoleRenderer;
        _sessionManager = sessionManager;
        _commandRouter = commandRouter;
        _state = state;
        _modelManager = modelManager;
    }

    public async Task RunAsync()
    {
        _consoleRenderer.WriteMessage(
            "SLLM | Type /help for available commands.");

        while (_state.IsRunning)
        {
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

            if (await _commandRouter.TryExecuteAsync(prompt))
            {
                continue;
            }

            if (_modelManager.ActiveClient == null)
            {
                _consoleRenderer.WriteWarning(
                    "No active model. Use /models and /model.");

                continue;
            }

            if (_state.ActiveSessionId == null)
            {
                var session = _sessionManager.CreateSession(
                    SessionManager.GenerateTitle(prompt));

                _state.ActiveSessionId = session.Id;
            }

            await GenerateAnswerAsync(
                _state.ActiveSessionId.Value,
                prompt);
        }

        _consoleRenderer.WriteMessage("\nHave a nice day!");
    }

    private async Task GenerateAnswerAsync(
        Guid sessionId,
        string prompt)
    {
        using var cancellationSource =
            new CancellationTokenSource();

        ConsoleCancelEventHandler cancelHandler = (sender, e) =>
        {
            e.Cancel = true;
            cancellationSource.Cancel();
        };

        Console.CancelKeyPress += cancelHandler;

        try
        {
            _consoleRenderer.WriteAssistantHeader();

            await foreach (var chunk in _chatService.SendMessageAsync(
                sessionId,
                prompt,
                cancellationSource.Token))
            {
                _consoleRenderer.WriteChunk(chunk);
            }
        }
        catch (OperationCanceledException)
            when (cancellationSource.IsCancellationRequested)
        {
            _consoleRenderer.WriteWarning(
                "\nOperation was canceled.");
        }
        finally
        {
            Console.CancelKeyPress -= cancelHandler;
        }
    }
}