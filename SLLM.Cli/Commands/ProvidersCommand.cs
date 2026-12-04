using SLLM.Cli.Commands.Interfaces;
using SLLM.Cli.Presentation;
using SLLM.Core.Services;

namespace SLLM.Cli.Commands;

public class ProvidersCommand : ICliCommand
{
    private readonly ProviderManager _providerManager;
    private readonly ModelManager _modelManager;
    private readonly ConsoleRenderer _renderer;

    public string Name => "/providers";

    public string Description => "List configured providers.";

    public ProvidersCommand(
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
        var providers = _providerManager.GetProviders();

        if (providers.Count == 0)
        {
            _renderer.WriteMessage(
                "No providers configured.");

            return Task.CompletedTask;
        }

        foreach (var (id, provider) in providers)
        {
            string active =
                _modelManager.ActiveProviderId == id
                    ? "*"
                    : " ";

            _renderer.WriteMessage(
                $"{active} {id} | {provider.Name} | " +
                $"{provider.Models.Count} models");
        }

        return Task.CompletedTask;
    }
}