using System.Diagnostics;
using System.Text.Json;
using SLLM.Cli.Commands.Interfaces;
using SLLM.Cli.Models;
using SLLM.Cli.Rendering;
using SLLM.Core.Tools.Models;
using SLLM.Core.Tools.Models;
using SLLM.Core.Tools.Services;

namespace SLLM.Cli.Commands;

public sealed class ToolCommand : ICliCommand
{
    private readonly ToolRegistry _registry;
    private readonly ToolExecutor _executor;
    private readonly ConsoleRenderer _renderer;
    private readonly CliState _state;

    private static readonly HashSet<string> AllowedTools =
        new(StringComparer.Ordinal)
        {
            "read_file"
        };

    public string Name => "/tool";

    public string Description =>
        "List or manually execute available tools.";

    public ToolCommand(
        ToolRegistry registry,
        ToolExecutor executor,
        ConsoleRenderer renderer,
        CliState state)
    {
        _registry = registry;
        _executor = executor;
        _renderer = renderer;
        _state = state;
    }

    public async Task ExecuteAsync(string[] args)
    {
        if (args.Length == 0)
        {
            ShowTools();
            return;
        }

        if (args[0] != "read_file" || args.Length < 2)
        {
            _renderer.WriteError(
                "Usage: /tool read_file <path>");

            return;
        }

        string path = string.Join(' ', args.Skip(1));

        if (path.Length >= 2 &&
            path.StartsWith('"') &&
            path.EndsWith('"'))
        {
            path = path[1..^1];
        }

        var call = new ToolCall(
            Id: Guid.NewGuid().ToString("N"),

            Name: "read_file",

            Arguments: JsonSerializer.Serialize(new
            {
                path
            }));

        var context = new ToolContext(
            SessionId: _state.ActiveSessionId,
            WorkspaceId: _state.ActiveWorkspaceId);

        using var cancellationSource =
            new CancellationTokenSource();

        ConsoleCancelEventHandler cancelHandler = (_, e) =>
        {
            e.Cancel = true;
            cancellationSource.Cancel();
        };

        Console.CancelKeyPress += cancelHandler;

        var stopwatch = Stopwatch.StartNew();

        try
        {
            var result = await _executor.ExecuteAsync(
                call,
                context,
                AllowedTools,
                cancellationSource.Token);

            stopwatch.Stop();

            if (result.Success)
            {
                _renderer.WriteMessage(
                    SanitizeTerminalOutput(result.Content));
            }
            else
            {
                _renderer.WriteError(
                    $"{result.ErrorCode}: {result.Content}");
            }

            _renderer.WriteMessage(
                $"\nExecution time: " +
                $"{stopwatch.Elapsed.TotalMilliseconds:F2} ms");
        }
        catch (OperationCanceledException)
            when (cancellationSource.IsCancellationRequested)
        {
            _renderer.WriteWarning(
                "\nTool execution canceled.");
        }
        finally
        {
            Console.CancelKeyPress -= cancelHandler;
        }
    }

    private void ShowTools()
    {
        _renderer.WriteMessage("\nAvailable tools:\n");

        foreach (var definition in _registry.GetDefinitions())
        {
            if (!AllowedTools.Contains(definition.Name))
                continue;

            _renderer.WriteMessage(
                $"  {definition.Name} | {definition.Description}");
        }
    }

    private static string SanitizeTerminalOutput(string text)
    {
        return new string(
            text.Where(character =>
                !char.IsControl(character) ||
                character is '\n' or '\t')
            .ToArray());
    }
}