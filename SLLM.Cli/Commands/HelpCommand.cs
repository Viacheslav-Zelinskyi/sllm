using Microsoft.Extensions.DependencyInjection;
using SLLM.Cli.Commands.Interfaces;
using SLLM.Cli.Presentation;

namespace SLLM.Cli.Commands;

public class HelpCommand : ICliCommand
{
    private readonly IServiceProvider _provider;
    private readonly ConsoleRenderer _renderer;

    public string Name => "/help";

    public string Description => "Show available commands";

    public HelpCommand(
        IServiceProvider provider,
        ConsoleRenderer renderer)
    {
        _provider = provider;
        _renderer = renderer;
    }

    public Task ExecuteAsync(string[] args)
    {
        var commands = _provider
            .GetServices<ICliCommand>()
            .OrderBy(command => command.Name);

        _renderer.WriteMessage("\nAvailable commands:\n");

        foreach (var command in commands)
        {
            _renderer.WriteMessage(
                $"  {command.Name,-15} {command.Description}");
        }

        return Task.CompletedTask;
    }
}