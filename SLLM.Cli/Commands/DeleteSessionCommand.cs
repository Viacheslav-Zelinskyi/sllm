using SLLM.Cli.Commands.Interfaces;
using SLLM.Cli.Models;
using SLLM.Cli.Rendering;
using SLLM.Core.Services;

namespace SLLM.Cli.Commands;

public class DeleteSessionCommand : ICliCommand
{
    private readonly CliState _state;
    private readonly SessionManager _sessionManager;
    private readonly ConsoleRenderer _renderer;

    public string Name => "/delete";

    public string Description => "Delete session: /delete <id>";

    public DeleteSessionCommand(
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
        if (args.Length != 1 ||
            !Guid.TryParse(args[0], out var id))
        {
            _renderer.WriteError("Usage: /delete <session-id>");

            return Task.CompletedTask;
        }

        if (!_renderer.Confirm($"Delete session {id} permanently?"))
        {
            _renderer.WriteMessage("Canceled.");
            return Task.CompletedTask;
        }

        if (!_sessionManager.DeleteSession(id))
        {
            _renderer.WriteError("Session not found.");

            return Task.CompletedTask;
        }

        if (_state.ActiveSessionId == id)
        {
            _state.ActiveSessionId = null;
        }

        _renderer.WriteMessage("Session deleted.");

        return Task.CompletedTask;
    }
}