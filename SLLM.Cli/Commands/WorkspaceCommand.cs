using SLLM.Cli.Commands.Interfaces;
using SLLM.Cli.Models;
using SLLM.Cli.Rendering;
using SLLM.Core.Workspaces;
using SLLM.Core.Workspaces.Models;

namespace SLLM.Cli.Commands;

public sealed class WorkspaceCommand : ICliCommand
{
    private readonly WorkspaceManager _workspaceManager;
    private readonly ConsoleRenderer _console;
    private readonly CliState _state;

    public string Name => "/workspace";

    public string Description =>
        "Manage project workspaces.";

    public WorkspaceCommand(
        WorkspaceManager workspaceManager,
        ConsoleRenderer console,
        CliState state)
    {
        _workspaceManager = workspaceManager;
        _console = console;
        _state = state;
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
        Console.Write("Workspace name: ");

        string? name = Console.ReadLine();

        if (string.IsNullOrWhiteSpace(name))
        {
            _console.WriteWarning(
                "Workspace creation canceled.");

            return;
        }

        Console.Write("Workspace path: ");

        string? path = Console.ReadLine();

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

        Console.Write(
            create
                ? "Create workspace? [y/N]: "
                : "Register workspace? [y/N]: ");

        if (!ReadConfirmation())
        {
            _console.WriteMessage("Canceled.");

            return;
        }

        var workspace = create
            ? _workspaceManager.CreateWorkspace(
                name, path)
            : _workspaceManager.RegisterWorkspace(
                name, path);

        _state.ActiveWorkspaceId = workspace.Id;

        _console.WriteMessage(
            $"Workspace registered: {workspace.Name}");

        _console.WriteMessage(
            $"ID: {workspace.Id}");

        Console.Write("Open workspace now? [y/N]: ");

        if (ReadConfirmation())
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

        _console.WriteMessage(
            $"Workspace opened: {workspace.Name}");
    }

    private void CloseWorkspace()
    {
        if (_workspaceManager.ActiveWorkspace == null)
        {
            _console.WriteMessage(
                "No active workspace.");

            return;
        }

        _workspaceManager.CloseWorkspace();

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

        Console.Write(
            "Remove workspace registration? [y/N]: ");

        if (!ReadConfirmation())
        {
            _console.WriteMessage("Canceled.");

            return;
        }

        if (_workspaceManager.UnregisterWorkspace(id))
        {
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

    private static bool ReadConfirmation()
    {
        string? answer = Console.ReadLine()?.Trim();

        return string.Equals(
            answer,
            "y",
            StringComparison.OrdinalIgnoreCase);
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