using SLLM.Cli.Commands.Interfaces;
using SLLM.Cli.Models;
using SLLM.Cli.Presentation;
using SLLM.Core.Services;

namespace SLLM.Cli.Commands;

public class RenameSessionCommand : ICliCommand
{
    private readonly CliState _state;
    private readonly SessionManager _sessionManager;
    private readonly ConsoleRenderer _renderer;

    public string Name => "/rename";

    public string Description => "Rename active session";

    public RenameSessionCommand(
        CliState state,
        SessionManager sessionManager,
        ConsoleRenderer renderer)
    {
        _state = state;
        _sessionManager = sessionManager;
        _renderer = renderer;
    }

    public Task ExecuteAsync(string[] args)
    {
        if (_state.ActiveSessionId == null)
        {
            _renderer.WriteError("No active session.");

            return Task.CompletedTask;
        }

        var title = string.Join(" ", args);

        if (string.IsNullOrWhiteSpace(title))
        {
            _renderer.WriteError("Usage: /rename <title>");

            return Task.CompletedTask;
        }

        _sessionManager.RenameSession(
            _state.ActiveSessionId.Value,
            title);

        _renderer.WriteMessage(
            $"Session renamed to: {title}");

        return Task.CompletedTask;
    }
}