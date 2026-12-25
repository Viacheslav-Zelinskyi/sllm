using SLLM.Core.Configuration;
using SLLM.Core.Storage;

namespace SLLM.Core.Services;

public class ProviderManager
{
    private readonly JsonFileStore<ProvidersOptions> _store;
    private readonly ProviderTemplateService _templateService;

    public ProviderManager(
        JsonFileStore<ProvidersOptions> store,
        ProviderTemplateService templateService)
    {
        _store = store;
        _templateService = templateService;
    }

    public IReadOnlyDictionary<string, ProviderOptions> GetProviders()
    {
        var providers = _store.Load();

        return providers.Providers;
    }

    public ProviderOptions? GetProvider(string providerId)
    {
        var providers = _store.Load();
        providers.Providers.TryGetValue(providerId, out var provider);


        return provider;
    }

    public ProviderOptions AddProvider(
        string providerId,
        string templateId,
        ProviderOptions? options = null)
    {
        var providers = _store.Load();

        var provider = options ?? _templateService
            .GetTemplate(templateId).Configuration;

        provider.TemplateId = templateId;

        providers.Providers.Add(providerId, provider);

        _store.Save(providers);

        return provider;
    }

    public bool RemoveProvider(string providerId)
    {
        var providers = _store.Load();

        if (!providers.Providers.Remove(providerId))
        {
            return false;
        }

        _store.Save(providers);

        return true;
    }

    public void AddModel(string providerId, string modelId)
    {
        modelId = modelId.Trim();
        if (modelId.Length == 0 || modelId.Any(c => char.IsWhiteSpace(c) || char.IsControl(c)))
        {
            throw new ArgumentException("Enter a model ID without spaces or control characters.", nameof(modelId));
        }

        var providers = _store.Load();
        if (!providers.Providers.TryGetValue(providerId, out var provider))
        {
            throw new KeyNotFoundException($"Provider '{providerId}' not found.");
        }

        if (!provider.Enabled)
        {
            throw new InvalidOperationException($"Provider '{providerId}' is disabled.");
        }

        if (!provider.Models.TryAdd(modelId, new ModelOptions { Name = modelId }))
        {
            throw new InvalidOperationException($"Model '{modelId}' already exists for provider '{providerId}'.");
        }

        _store.Save(providers);
    }

    public void SetModelTools(string providerId, string modelId, bool enabled)
    {
        var providers = _store.Load();
        if (!providers.Providers.TryGetValue(providerId, out var provider))
            throw new KeyNotFoundException($"Provider '{providerId}' not found.");

        if (!provider.Models.TryGetValue(modelId, out var model))
            throw new KeyNotFoundException($"Model '{modelId}' not found for provider '{providerId}'.");

        if (model.Capabilities.Tools != enabled)
        {
            model.Capabilities.Tools = enabled;
            _store.Save(providers);
        }
    }

    public void UpdateProvider(
        string providerId,
        ProviderOptions options)
    {
        var providers = _store.Load();

        if (!providers.Providers.ContainsKey(providerId))
        {
            throw new KeyNotFoundException(
                $"Provider '{providerId}' not found.");
        }

        providers.Providers[providerId] = options;

        _store.Save(providers);
    }

    public int AddDiscoveredChatGptModels(
        string providerId,
        string credentialId,
        IReadOnlyDictionary<string, ModelOptions> models)
    {
        var providers = _store.Load();
        if (!providers.Providers.TryGetValue(providerId, out var provider) ||
            !provider.Enabled || provider.Type != ProviderType.ChatGPT ||
            provider.CredentialId != credentialId)
        {
            throw new InvalidOperationException("ChatGPT provider changed while loading its model catalog.");
        }

        int added = 0;
        foreach (var (id, model) in models)
        {
            if (provider.Models.TryAdd(id, model))
                added++;
        }

        if (added > 0)
            _store.Save(providers);

        return added;
    }
}
