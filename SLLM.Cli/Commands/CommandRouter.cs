using SLLM.Cli.Commands.Interfaces;
using SLLM.Cli.Rendering;

namespace SLLM.Cli.Commands;

public class CommandRouter
{
    private readonly Dictionary<string, ICliCommand> _commands;
    private readonly ConsoleRenderer _renderer;

    internal IEnumerable<ICliCommand> Commands => _commands.Values;

    public CommandRouter(
        IEnumerable<ICliCommand> commands,
        ConsoleRenderer renderer)
    {
        _commands = commands.ToDictionary(
            command => command.Name,
            StringComparer.OrdinalIgnoreCase);

        _renderer = renderer;
    }

    public async Task<bool> TryExecuteAsync(string input)
    {
        input = input.TrimStart();

        if (!input.StartsWith('/'))
        {
            return false;
        }

        var parts = input.Split(
            ' ', StringSplitOptions.RemoveEmptyEntries);

        var name = parts[0];

        if (!_commands.TryGetValue(name, out var command))
        {
            _renderer.WriteError(
                $"Unknown command: {name}. Type /help.");

            return true;
        }

        var args = parts.Skip(1).ToArray();

        try
        {
            await command.ExecuteAsync(args);
        }
        catch (Exception ex) when (
            ex is InvalidOperationException
            or KeyNotFoundException
            or ArgumentException
            or NotSupportedException
            or IOException)
        {
            _renderer.WriteError(ex.Message);
        }

        return true;
    }
}