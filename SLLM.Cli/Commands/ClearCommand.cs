using SLLM.Cli.Commands.Interfaces;
using SLLM.Cli.Presentation;

namespace SLLM.Cli.Commands;

public class ClearCommand : ICliCommand
{
    private readonly ConsoleRenderer _renderer;

    public string Name => "/clear";

    public string Description => "Clear terminal";

    public ClearCommand(ConsoleRenderer renderer)
    {
        _renderer = renderer;
    }

    public Task ExecuteAsync(string[] args)
    {
        _renderer.Clear();

        return Task.CompletedTask;
    }
}