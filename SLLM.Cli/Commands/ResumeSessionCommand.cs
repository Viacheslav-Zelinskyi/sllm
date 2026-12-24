using SLLM.Cli.Commands.Interfaces;
using SLLM.Cli.Models;
using SLLM.Cli.Rendering;
using SLLM.Core.Services;
using SLLM.Core.Workspaces;

namespace SLLM.Cli.Commands;

public class ResumeSessionCommand : ICliCommand
{
    private readonly CliState _state;
    private readonly SessionManager _sessionManager;
    private readonly ConsoleRenderer _renderer;
    private readonly WorkspaceManager _workspaces;

    public string Name => "/resume";

    public string Description => "Resume session: /resume <id>";

    public ResumeSessionCommand(
        CliState state,
        SessionManager sessionManager,
        ConsoleRenderer renderer,
        WorkspaceManager workspaces)
    {
        _state = state;
        _sessionManager = sessionManager;
        _renderer = renderer;
        _workspaces = workspaces;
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

        _workspaces.CloseWorkspace();
        _state.ActiveWorkspaceId = null;
        if (session.WorkspaceId is { } workspaceId)
        {
            try
            {
                _state.ActiveWorkspaceId = _workspaces.OpenWorkspace(workspaceId).Id;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or
                ArgumentException or InvalidOperationException or System.Text.Json.JsonException)
            {
                _renderer.WriteWarning($"Session resumed without its workspace: {ex.Message}");
            }
        }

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