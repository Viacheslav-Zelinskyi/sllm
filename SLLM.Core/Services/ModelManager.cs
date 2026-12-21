using SLLM.Core.Configuration;
using SLLM.Core.Factories;
using SLLM.Core.Interfaces;
using SLLM.Core.Storage;

namespace SLLM.Core.Services;

public class ModelManager
{
    private readonly ProviderManager _providerManager;
    private readonly LlmClientFactory _clientFactory;
    private readonly ICredentialStore _credentialStore;
    private readonly JsonFileStore<AppSettings> _settingsStore;

    public string? ActiveProviderId { get; private set; }

    public string? ActiveModelId { get; private set; }

    public ILlmClient? ActiveClient { get; private set; }

    public ModelManager(
        ProviderManager providerManager,
        LlmClientFactory clientFactory,
        ICredentialStore credentialStore,
        JsonFileStore<AppSettings> settingsStore
        )
    {
        _providerManager = providerManager;
        _clientFactory = clientFactory;
        _credentialStore = credentialStore;
        _settingsStore = settingsStore;
    }

    public bool RestoreSelection()
    {
        var selection = _settingsStore.Load().LastSelectedModel;

        if (selection == null)
        {
            return false;
        }

        SelectModel(
            selection.Value.ProviderId,
            selection.Value.ModelId);

        return true;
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

        string? apiKey =
            provider.Type == ProviderType.ChatGPT ||
            provider.CredentialId == null
                ? null
                : _credentialStore.Get(provider.CredentialId);

        var client = _clientFactory.Create(
            provider, modelId, apiKey);

        ActiveClient = client;
        ActiveProviderId = providerId;
        ActiveModelId = modelId;

        var settings = _settingsStore.Load();

        settings.LastSelectedModel =
            new LastSelectedModelConfig(providerId, modelId);

        _settingsStore.Save(settings);
    }

    public void ClearSelection()
    {
        ActiveClient = null;
        ActiveProviderId = null;
        ActiveModelId = null;
        
        var settings = _settingsStore.Load();
        settings.LastSelectedModel = null;
        _settingsStore.Save(settings);
    }
}