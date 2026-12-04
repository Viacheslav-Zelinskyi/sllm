using SLLM.Core.Configuration;

namespace SLLM.Core.Services;

public class ProviderManager
{
    private readonly ProviderConfigurationStore _providerConfigurationStore;
    private readonly ProviderTemplateService _providerTemplateService;

    public ProviderManager(ProviderConfigurationStore providerConfigurationStore,
        ProviderTemplateService providerTemplateService)
    {
        _providerConfigurationStore = providerConfigurationStore;
        _providerTemplateService = providerTemplateService;
    }

    public IReadOnlyDictionary<string, ProviderOptions> GetProviders()
    {
        var providers = _providerConfigurationStore.Load();

        return providers.Providers;
    }

    public ProviderOptions? GetProvider(string providerId)
    {
        var providers = _providerConfigurationStore.Load();
        providers.Providers.TryGetValue(providerId, out var provider);


        return provider;
    }

    public ProviderOptions AddProvider(
        string providerId,
        string templateId,
        ProviderOptions? options = null)
    {
        var providers = _providerConfigurationStore.Load();

        var provider = options ?? _providerTemplateService
            .GetTemplate(templateId).Configuration;

        provider.TemplateId = templateId;

        providers.Providers.Add(providerId, provider);

        _providerConfigurationStore.Save(providers);

        return provider;
    }

    public bool RemoveProvider(string providerId)
    {
        var providers = _providerConfigurationStore.Load();

        if (!providers.Providers.Remove(providerId))
        {
            return false;
        }

        _providerConfigurationStore.Save(providers);

        return true;
    }

    public void UpdateProvider(
        string providerId,
        ProviderOptions options)
    {
        var providers = _providerConfigurationStore.Load();

        if (!providers.Providers.ContainsKey(providerId))
        {
            throw new KeyNotFoundException(
                $"Provider '{providerId}' not found.");
        }

        providers.Providers[providerId] = options;

        _providerConfigurationStore.Save(providers);
    }
}
