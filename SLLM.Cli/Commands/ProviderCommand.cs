using SLLM.Cli.Commands.Interfaces;
using SLLM.Cli.Presentation;
using SLLM.Core.Configuration;
using SLLM.Core.Interfaces;
using SLLM.Core.Services;

namespace SLLM.Cli.Commands;

public class ProviderCommand : ICliCommand
{
    private readonly ProviderManager _providerManager;
    private readonly ProviderTemplateService _templateService;
    private readonly ModelManager _modelManager;
    private readonly ICredentialStore _credentialStore;
    private readonly ConsoleRenderer _renderer;

    public string Name => "/provider";

    public string Description => "Manage providers.";

    public ProviderCommand(
        ProviderManager providerManager,
        ProviderTemplateService templateService,
        ModelManager modelManager,
        ICredentialStore credentialStore,
        ConsoleRenderer renderer)
    {
        _providerManager = providerManager;
        _templateService = templateService;
        _modelManager = modelManager;
        _credentialStore = credentialStore;
        _renderer = renderer;
    }

    public Task ExecuteAsync(string[] args)
    {
        if (args.Length == 0)
        {
            PrintUsage();
            return Task.CompletedTask;
        }

        switch (args[0].ToLowerInvariant())
        {
            case "templates":
                ShowTemplates();
                break;

            case "add" when args.Length >= 2:
                AddProvider(
                    args[1],
                    args.Length >= 3 ? args[2] : args[1]);
                break;

            case "edit" when args.Length == 2:
                EditProvider(args[1]);
                break;

            case "remove" when args.Length == 2:
                RemoveProvider(args[1]);
                break;

            default:
                PrintUsage();
                break;
        }

        return Task.CompletedTask;
    }

    private void ShowTemplates()
    {
        foreach (var id in _templateService.GetTemplates())
        {
            var template = _templateService.GetTemplate(id);

            _renderer.WriteMessage(
                $"{id} | {template.Configuration.Name}");
        }
    }

    private void PrintUsage()
    {
        _renderer.WriteMessage(
            """
            /provider templates
            /provider add <templateId> [providerId]
            /provider edit <providerId>
            /provider remove <providerId>
            """);
    }

    private void AddProvider(
        string templateId,
        string providerId)
    {
        if (_providerManager.GetProvider(providerId) != null)
        {
            _renderer.WriteError(
                $"Provider '{providerId}' already exists.");

            return;
        }

        var template = _templateService.GetTemplate(templateId);
        var provider = template.Configuration;

        EditFields(provider, template.Setup);

        if (!ConfigureCredentials(
            providerId, provider, template.Setup))
        {
            return;
        }

        _providerManager.AddProvider(
            providerId, templateId, provider);

        _renderer.WriteMessage(
            $"Provider '{providerId}' added.");
    }

    private void EditProvider(string providerId)
    {
        var provider = _providerManager.GetProvider(providerId)
            ?? throw new KeyNotFoundException(
                $"Provider '{providerId}' not found.");

        var template = _templateService.GetTemplate(
            provider.TemplateId
                ?? throw new InvalidOperationException(
                    "Provider template is not configured."));

        string previousUrl = provider.BaseUrl;

        EditFields(provider, template.Setup);

        if (previousUrl != provider.BaseUrl)
        {
            _renderer.WriteWarning(
                "Endpoint changed. Re-enter the API key.");

            provider.CredentialId = null;
        }

        if (!ConfigureCredentials(
            providerId, provider, template.Setup))
        {
            return;
        }

        _providerManager.UpdateProvider(
            providerId, provider);

        if (_modelManager.ActiveProviderId == providerId)
        {
            _modelManager.ClearSelection();
        }

        _renderer.WriteMessage(
            $"Provider '{providerId}' updated.");
    }

    private void RemoveProvider(string providerId)
    {
        var provider = _providerManager.GetProvider(providerId);

        if (provider == null)
        {
            _renderer.WriteError("Provider not found.");
            return;
        }

        if (!_providerManager.RemoveProvider(providerId))
        {
            return;
        }

        if (provider.CredentialId != null)
        {
            _credentialStore.Remove(provider.CredentialId);
        }

        if (_modelManager.ActiveProviderId == providerId)
        {
            _modelManager.ClearSelection();
        }

        _renderer.WriteMessage(
            $"Provider '{providerId}' removed.");
    }

    private void EditFields(
        ProviderOptions provider,
        ProviderSetupOptions setup)
    {
        foreach (var field in setup.EditableFields)
        {
            switch (field)
            {
                case ProviderEditableField.Name:
                    provider.Name = _renderer.ReadValue(
                        "Name", provider.Name);
                    break;

                case ProviderEditableField.BaseUrl:
                    provider.BaseUrl = _renderer.ReadValue(
                        "Base URL", provider.BaseUrl);
                    break;

                case ProviderEditableField.Models:
                    EditModels(provider);
                    break;
            }
        }
    }

    private void EditModels(ProviderOptions provider)
    {
        foreach (var id in provider.Models.Keys)
        {
            _renderer.WriteMessage($"  {id}");
        }

        while (true)
        {
            string modelId = _renderer.ReadValue(
                "Model ID to add, Enter to finish");

            if (string.IsNullOrWhiteSpace(modelId))
            {
                break;
            }

            provider.Models.TryAdd(
                modelId,
                new ModelOptions
                {
                    Name = modelId
                });
        }
    }

    private bool ConfigureCredentials(
        string providerId,
        ProviderOptions provider,
        ProviderSetupOptions setup)
    {
        var authentication = setup.Authentication;

        if (authentication.Type == AuthenticationType.None)
        {
            return true;
        }

        if (authentication.Type != AuthenticationType.ApiKey)
        {
            _renderer.WriteError(
                "Authentication type is not implemented.");

            return false;
        }

        string credentialId = provider.CredentialId
            ?? $"provider:{providerId}";

        string? existingSecret = provider.CredentialId == null
            ? null
            : _credentialStore.Get(credentialId);

        string secret = _renderer.ReadSecret(
            existingSecret == null
                ? "API key: "
                : "API key (Enter to keep existing): ");

        if (string.IsNullOrWhiteSpace(secret))
        {
            if (existingSecret != null)
            {
                return true;
            }

            if (authentication.Required)
            {
                _renderer.WriteError("API key is required.");
                return false;
            }

            return true;
        }

        _credentialStore.Set(credentialId, secret);

        provider.CredentialId = credentialId;

        return true;
    }
}