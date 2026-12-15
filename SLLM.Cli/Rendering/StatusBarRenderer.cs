using SLLM.Core.Services;
using SLLM.Core.Workspaces;

namespace SLLM.Cli.Rendering;

public sealed class StatusBarRenderer
{
    private readonly ConsoleRenderer _console;
    private readonly WorkspaceManager _workspaceManager;
    private readonly ModelManager _modelManager;

    public StatusBarRenderer(
        ConsoleRenderer console,
        WorkspaceManager workspaceManager,
        ModelManager modelManager)
    {
        _console = console;
        _workspaceManager = workspaceManager;
        _modelManager = modelManager;
    }

    public void Render()
    {
        if (Console.IsOutputRedirected)
            return;

        var workspace =
            _workspaceManager.ActiveWorkspace;

        string workspaceName = Sanitize(
            workspace?.Name ?? "No workspace");

        string modelName = Sanitize(
            _modelManager.ActiveModelId ?? "No model");

        string providerName = Sanitize(
            _modelManager.ActiveProviderId ?? "");

        const string mode = "Chat";

        string model = string.IsNullOrEmpty(providerName)
            ? modelName
            : $"{providerName}/{modelName}";

        string status =
            $" {mode} | {workspaceName} | {model} ";

        int width = Math.Max(
            1, Console.WindowWidth - 1);

        Console.WriteLine();

        _console.WriteColored(
            new string('─', width) + "\n",
            ConsoleColor.DarkGray);

        if (status.Length > width)
        {
            _console.WriteColored(
                Truncate(status, width) + "\n",
                ConsoleColor.DarkGray);

            return;
        }

        _console.WriteColored(
            $" {mode}",
            ConsoleColor.Cyan);

        _console.WriteColored(
            " | ",
            ConsoleColor.DarkGray);

        _console.WriteColored(
            workspaceName,
            workspace == null
                ? ConsoleColor.DarkGray
                : ConsoleColor.Yellow);

        _console.WriteColored(
            " | ",
            ConsoleColor.DarkGray);

        _console.WriteColored(
            model,
            ConsoleColor.Gray);

        Console.WriteLine();
    }

    private static string Truncate(
        string text,
        int maxLength)
    {
        if (text.Length <= maxLength)
            return text;

        if (maxLength <= 3)
            return text[..maxLength];

        return text[..(maxLength - 3)] + "...";
    }

    private static string Sanitize(string text)
    {
        return new string(
            text.Where(character =>
                !char.IsControl(character))
                .ToArray());
    }
}