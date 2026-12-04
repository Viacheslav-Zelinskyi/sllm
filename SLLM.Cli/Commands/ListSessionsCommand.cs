using SLLM.Cli.Commands.Interfaces;
using SLLM.Cli.Models;
using SLLM.Cli.Presentation;
using SLLM.Core.Services;

namespace SLLM.Cli.Commands;

public class ListSessionsCommand : ICliCommand
{
    private readonly SessionManager _sessionManager;
    private readonly ConsoleRenderer _renderer;
    private readonly CliState _state;

    public string Name => "/sessions";

    public string Description => "List saved sessions";

    public ListSessionsCommand(
        SessionManager sessionManager,
        ConsoleRenderer renderer,
        CliState state)
    {
        _sessionManager = sessionManager;
        _renderer = renderer;
        _state = state;
    }

    public Task ExecuteAsync(string[] args)
    {
        var sessions = _sessionManager.GetSessions();

        if (sessions.Count == 0)
        {
            _renderer.WriteMessage("No sessions found.");

            return Task.CompletedTask;
        }

        _renderer.WriteMessage("\nSaved sessions:\n");

        foreach (var session in sessions)
        {
            var marker = session.Id == _state.ActiveSessionId
                ? "*"
                : " ";

            _renderer.WriteMessage(
                $"{marker} {session.Id} | " +
                $"{session.Title} | " +
                $"{session.UpdatedAt:yyyy-MM-dd HH:mm:ss} UTC");
        }

        return Task.CompletedTask;
    }
}