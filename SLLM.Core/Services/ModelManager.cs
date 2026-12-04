using SLLM.Core.Factories;
using SLLM.Core.Interfaces;

namespace SLLM.Core.Services;

public class ModelManager
{
    private readonly ProviderManager _providerManager;
    private readonly LlmClientFactory _clientFactory;
    private readonly ICredentialStore _credentialStore;

    public string? ActiveProviderId { get; private set; }

    public string? ActiveModelId { get; private set; }

    public ILlmClient? ActiveClient { get; private set; }

    public ModelManager(
        ProviderManager providerManager,
        LlmClientFactory clientFactory,
        ICredentialStore credentialStore)
    {
        _providerManager = providerManager;
        _clientFactory = clientFactory;
        _credentialStore = credentialStore;
    }

    public void SelectModel(
        string providerId,
        string modelId)
    {
        var provider = _providerManager.GetProvider(providerId)
            ?? throw new KeyNotFoundException(
                $"Provider '{providerId}' not found.");

        if (!provider.Enabled)
        {
            throw new InvalidOperationException(
                $"Provider '{providerId}' is disabled.");
        }

        if (!provider.Models.ContainsKey(modelId))
        {
            throw new KeyNotFoundException(
                $"Model '{modelId}' not found.");
        }

        string? apiKey = provider.CredentialId == null
            ? null
            : _credentialStore.Get(provider.CredentialId);

        var client = _clientFactory.Create(
            provider, modelId, apiKey);

        ActiveClient = client;
        ActiveProviderId = providerId;
        ActiveModelId = modelId;
    }

    public void ClearSelection()
    {
        ActiveClient = null;
        ActiveProviderId = null;
        ActiveModelId = null;
    }
}