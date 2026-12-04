using SLLM.Cli.Commands.Interfaces;
using SLLM.Cli.Models;
using SLLM.Cli.Presentation;
using SLLM.Core.Services;

namespace SLLM.Cli.Commands;

public class ResumeSessionCommand : ICliCommand
{
    private readonly CliState _state;
    private readonly SessionManager _sessionManager;
    private readonly ConsoleRenderer _renderer;

    public string Name => "/resume";

    public string Description => "Resume session: /resume <id>";

    public ResumeSessionCommand(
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
            _renderer.WriteError("Usage: /resume <session-id>");

            return Task.CompletedTask;
        }

        var session = _sessionManager.GetSession(id);

        if (session == null)
        {
            _renderer.WriteError("Session not found.");

            return Task.CompletedTask;
        }

        var messages = _sessionManager.GetMessages(id);

        _state.ActiveSessionId = session.Id;

        _renderer.WriteMessage(
            $"\nSession resumed: {session.Title}\n");

        foreach (var message in messages)
        {
            _renderer.WriteChatMessage(message);
        }

        return Task.CompletedTask;
    }
}