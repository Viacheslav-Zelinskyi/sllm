using SLLM.Cli.Commands.Interfaces;
using SLLM.Cli.Presentation;
using SLLM.Core.Services;

namespace SLLM.Cli.Commands;

public class ModelsCommand : ICliCommand
{
    private readonly ProviderManager _providerManager;
    private readonly ModelManager _modelManager;
    private readonly ConsoleRenderer _renderer;

    public string Name => "/models";

    public string Description => "List available models.";

    public ModelsCommand(
        ProviderManager providerManager,
        ModelManager modelManager,
        ConsoleRenderer renderer)
    {
        _providerManager = providerManager;
        _modelManager = modelManager;
        _renderer = renderer;
    }

    public Task ExecuteAsync(string[] args)
    {
        foreach (var (providerId, provider)
            in _providerManager.GetProviders())
        {
            if (!provider.Enabled)
            {
                continue;
            }

            _renderer.WriteMessage($"\n{providerId}:");

            foreach (var (modelId, model) in provider.Models)
            {
                bool isActive =
                    _modelManager.ActiveProviderId == providerId &&
                    _modelManager.ActiveModelId == modelId;

                string marker = isActive ? "*" : " ";

                _renderer.WriteMessage(
                    $"  {marker} {modelId} | {model.Name}");
            }
        }

        return Task.CompletedTask;
    }
}