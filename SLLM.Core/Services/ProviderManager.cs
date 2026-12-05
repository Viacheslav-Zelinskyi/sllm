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
}
