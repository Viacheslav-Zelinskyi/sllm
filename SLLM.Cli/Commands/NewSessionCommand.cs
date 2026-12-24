using SLLM.Cli.Commands.Interfaces;
using SLLM.Cli.Models;
using SLLM.Cli.Rendering;
using SLLM.Core.Services;

namespace SLLM.Cli.Commands;

public class NewSessionCommand : ICliCommand
{
    private readonly CliState _state;
    private readonly SessionManager _sessionManager;
    private readonly ConsoleRenderer _renderer;

    public string Name => "/new";

    public string Description => "Create a new session";

    public NewSessionCommand(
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
        var title = args.Length > 0
            ? string.Join(" ", args)
            : "New chat";

        var session = _sessionManager.CreateSession(title, _state.ActiveWorkspaceId);

        _state.ActiveSessionId = session.Id;

        _renderer.WriteMessage(
            $"Session created: {session.Title}");

        return Task.CompletedTask;
    }
}