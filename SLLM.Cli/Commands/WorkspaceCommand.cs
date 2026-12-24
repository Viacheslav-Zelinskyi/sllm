using SLLM.Cli.Commands.Interfaces;
using SLLM.Cli.Models;
using SLLM.Cli.Rendering;
using SLLM.Core.Services;
using SLLM.Core.Workspaces;
using SLLM.Core.Workspaces.Models;

namespace SLLM.Cli.Commands;

public sealed class WorkspaceCommand : ICliCommand
{
    private readonly WorkspaceManager _workspaceManager;
    private readonly ConsoleRenderer _console;
    private readonly CliState _state;
    private readonly SessionManager _sessions;

    public string Name => "/workspace";

    public string Description =>
        "Manage project workspaces.";

    public WorkspaceCommand(
        WorkspaceManager workspaceManager,
        ConsoleRenderer console,
        CliState state,
        SessionManager sessions)
    {
        _workspaceManager = workspaceManager;
        _console = console;
        _state = state;
        _sessions = sessions;
    }

    public Task ExecuteAsync(string[] args)
    {
        try
        {
            if (args.Length == 0)
            {
                ShowActiveWorkspace();

                return Task.CompletedTask;
            }

            switch (args[0].ToLowerInvariant())
            {
                case "list" when args.Length == 1:
                    ListWorkspaces();
                    break;

                case "create" when args.Length == 1:
                    AddWorkspace(create: true);
                    break;

                case "add" when args.Length == 1:
                    AddWorkspace(create: false);
                    break;

                case "open" when args.Length == 2:
                    OpenWorkspace(args[1]);
                    break;

                case "close" when args.Length == 1:
                    CloseWorkspace();
                    break;

                case "remove" when args.Length == 2:
                    RemoveWorkspace(args[1]);
                    break;

                case "help":
                    ShowHelp();
                    break;

                default:
                    ShowHelp();
                    break;
            }
        }
        catch (Exception exception)
            when (exception is IOException
                or UnauthorizedAccessException
                or ArgumentException
                or InvalidOperationException
                or System.Text.Json.JsonException)
        {
            _console.WriteError(exception.Message);
        }

        return Task.CompletedTask;
    }

    private void ShowActiveWorkspace()
    {
        var workspace =
            _workspaceManager.ActiveWorkspace;

        if (workspace == null)
        {
            _console.WriteMessage(
                "No active workspace.");

            _console.WriteMessage(
                "Use /workspace list, create or add.");

            return;
        }

        PrintWorkspace(workspace);
    }

    private void ListWorkspaces()
    {
        var workspaces =
            _workspaceManager.GetWorkspaces();

        if (workspaces.Count == 0)
        {
            _console.WriteMessage(
                "No registered workspaces.");

            return;
        }

        var activeId =
            _workspaceManager.ActiveWorkspace?.Id;

        foreach (var workspace in workspaces)
        {
            string marker =
                workspace.Id == activeId ? "*" : " ";

            _console.WriteMessage(
                $"{marker} {workspace.Id} | " +
                $"{workspace.Name}");

            _console.WriteMessage(
                $"  {workspace.RootPath}");
        }
    }

    private void AddWorkspace(bool create)
    {
        if (!create && _console.Display is { } display)
        {
            if (display.PickFolder() is not { } folder)
                return;

            string root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder));
            var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
            var existing = _workspaceManager.GetWorkspaces().FirstOrDefault(w => string.Equals(w.RootPath, root, comparison));
            if (existing is not null)
            {
                OpenWorkspace(existing.Id.ToString());
                return;
            }

            string folderName = Path.GetFileName(root);
            if (!_console.Confirm($"Register and open this folder?\n{root}"))
                return;

            var registered = _workspaceManager.RegisterWorkspace(folderName.Length == 0 ? root : folderName, root);
            OpenWorkspace(registered.Id.ToString());
            return;
        }

        string? name = _console.Prompt("Workspace name: ");

        if (string.IsNullOrWhiteSpace(name))
        {
            _console.WriteWarning(
                "Workspace creation canceled.");

            return;
        }

        string? path = _console.Prompt("Workspace path: ");

        if (string.IsNullOrWhiteSpace(path))
        {
            _console.WriteWarning(
                "Workspace creation canceled.");

            return;
        }

        path = path.Trim().Trim('"');

        if (!Path.IsPathFullyQualified(path))
        {
            _console.WriteError(
                "An absolute path is required.");

            return;
        }

        path = Path.GetFullPath(path);

        _console.WriteMessage(
            $"Name: {name.Trim()}");

        _console.WriteMessage(
            $"Path: {path}");

        if (!_console.Confirm($"{(create ? "Create" : "Register")} workspace '{name.Trim()}' at {path}?"))
        {
            _console.WriteMessage("Canceled.");

            return;
        }

        var workspace = create
            ? _workspaceManager.CreateWorkspace(
                name, path)
            : _workspaceManager.RegisterWorkspace(
                name, path);

        _console.WriteMessage(
            $"Workspace registered: {workspace.Name}");

        _console.WriteMessage(
            $"ID: {workspace.Id}");

        if (_console.Confirm("Open workspace now?"))
        {
            OpenWorkspace(workspace.Id.ToString());
        }
    }

    private void OpenWorkspace(string value)
    {
        if (!TryParseId(value, out Guid id))
            return;

        var workspace =
            _workspaceManager.OpenWorkspace(id);
        try
        {
            if (_state.ActiveSessionId is { } sessionId)
                _sessions.SetWorkspace(sessionId, workspace.Id);
        }
        catch
        {
            _workspaceManager.CloseWorkspace();
            _state.ActiveWorkspaceId = null;
            throw;
        }
        _state.ActiveWorkspaceId = workspace.Id;

        _console.WriteMessage(
            $"Workspace opened: {workspace.Name}");
    }

    private void CloseWorkspace()
    {
        _workspaceManager.CloseWorkspace();
        _state.ActiveWorkspaceId = null;
        if (_state.ActiveSessionId is { } sessionId)
            _sessions.SetWorkspace(sessionId, null);

        _console.WriteMessage(
            "Workspace closed.");
    }

    private void RemoveWorkspace(string value)
    {
        if (!TryParseId(value, out Guid id))
            return;

        var workspace =
            _workspaceManager.GetWorkspace(id);

        if (workspace == null ||
            workspace.Kind != WorkspaceKind.Persistent)
        {
            _console.WriteError(
                "Persistent workspace was not found.");

            return;
        }

        PrintWorkspace(workspace);

        _console.WriteWarning(
            "Only registration will be removed. " +
            "Project files will not be deleted.");

        if (!_console.Confirm($"Remove registration for '{workspace.Name}'? Project files will not be deleted."))
        {
            _console.WriteMessage("Canceled.");

            return;
        }

        if (_workspaceManager.UnregisterWorkspace(id))
        {
            _state.ActiveWorkspaceId = _workspaceManager.ActiveWorkspace?.Id;
            _console.WriteMessage(
                "Workspace registration removed.");
        }
        else
        {
            _console.WriteWarning(
                "Workspace was not found.");
        }
    }

    private void PrintWorkspace(Workspace workspace)
    {
        _console.WriteMessage(
            $"ID: {workspace.Id}");

        _console.WriteMessage(
            $"Name: {workspace.Name}");

        _console.WriteMessage(
            $"Path: {workspace.RootPath}");

        _console.WriteMessage(
            $"Kind: {workspace.Kind}");
    }

    private bool TryParseId(
        string value,
        out Guid id)
    {
        if (Guid.TryParse(value, out id))
        {
            return true;
        }

        _console.WriteError(
            "Invalid workspace ID.");

        return false;
    }

    private void ShowHelp()
    {
        _console.WriteMessage(
            """
            Workspace commands:

              /workspace             Show active workspace
              /workspace list        List workspaces
              /workspace create      Create new workspace
              /workspace add         Register existing directory
              /workspace open <id>   Open workspace
              /workspace close       Close workspace
              /workspace remove <id> Remove registration
              /workspace help        Show help
            """);
    }
}