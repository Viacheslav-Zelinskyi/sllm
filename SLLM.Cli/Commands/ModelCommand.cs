using SLLM.Cli.Commands.Interfaces;
using SLLM.Cli.Presentation;
using SLLM.Core.Services;

namespace SLLM.Cli.Commands;

public class ModelCommand : ICliCommand
{
    private readonly ModelManager _modelManager;
    private readonly ConsoleRenderer _renderer;

    public string Name => "/model";

    public string Description => "Select an active model.";

    public ModelCommand(
        ModelManager modelManager,
        ConsoleRenderer renderer)
    {
        _modelManager = modelManager;
        _renderer = renderer;
    }

    public Task ExecuteAsync(string[] args)
    {
        if (args.Length == 0)
        {
            _renderer.WriteMessage(
                _modelManager.ActiveModelId == null
                    ? "No active model."
                    : $"{_modelManager.ActiveProviderId} | " +
                      $"{_modelManager.ActiveModelId}");

            return Task.CompletedTask;
        }

        if (args.Length != 2)
        {
            _renderer.WriteError(
                "Usage: /model <providerId> <modelId>");

            return Task.CompletedTask;
        }

        _modelManager.SelectModel(args[0], args[1]);

        _renderer.WriteMessage(
            $"Active model: {_modelManager.ActiveModelId}");

        return Task.CompletedTask;
    }
}