using SLLM.Cli.Commands.Interfaces;
using SLLM.Cli.Rendering;
using SLLM.Core.Authentication.OpenAI;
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
    private readonly OpenAiAuthService _openAiAuthService;
    private readonly OpenAiTokenStore _openAiTokenStore;
    private readonly OpenAiModelService _openAiModelService;

    public string Name => "/provider";

    public string Description => "Manage providers.";

    public ProviderCommand(
        ProviderManager providerManager,
        ProviderTemplateService templateService,
        ModelManager modelManager,
        ICredentialStore credentialStore,
        ConsoleRenderer renderer,
        OpenAiAuthService openAiAuthService,
        OpenAiTokenStore openAiTokenStore,
        OpenAiModelService openAiModelService)
    {
        _providerManager = providerManager;
        _templateService = templateService;
        _modelManager = modelManager;
        _credentialStore = credentialStore;
        _renderer = renderer;
        _openAiAuthService = openAiAuthService;
        _openAiTokenStore = openAiTokenStore;
        _openAiModelService = openAiModelService;
    }

    public async Task ExecuteAsync(string[] args)
    {
        if (args.Length == 0)
        {
            PrintUsage();
            return;
        }

        switch (args[0].ToLowerInvariant())
        {
            case "templates":
                ShowTemplates();
                break;

            case "add" when args.Length >= 2:
                await AddProviderAsync(
                    args[1],
                    args.Length >= 3 ? args[2] : args[1]);
                break;

            case "edit" when args.Length == 2:
                await EditProviderAsync(args[1]);
                break;

            case "refresh-models" when args.Length <= 2:
                await RefreshChatGptModelsAsync(args.Length == 2 ? args[1] : null);
                break;

            case "model-tools" when args.Length == 4 && bool.TryParse(args[3], out bool enabled):
                _providerManager.SetModelTools(args[1], args[2], enabled);
                _renderer.WriteMessage($"Tools {(enabled ? "enabled" : "disabled")} for '{args[1]}/{args[2]}'.");
                if (_modelManager.ActiveProviderId == args[1] && _modelManager.ActiveModelId == args[2])
                    _renderer.WriteMessage($"Reload the active model with /model {args[1]} {args[2]} or restart SLLM.");
                break;

            case "remove" when args.Length == 2:
                RemoveProvider(args[1]);
                break;

            default:
                PrintUsage();
                break;
        }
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
            /provider refresh-models [providerId]
            /provider model-tools <providerId> <modelId> <true|false>
            /provider remove <providerId>
            """);
    }

    private async Task AddProviderAsync(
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

        if (!await ConfigureCredentialsAsync(
            providerId, provider, template.Setup))
        {
            return;
        }

        _providerManager.AddProvider(
            providerId, templateId, provider);

        _renderer.WriteMessage(
            $"Provider '{providerId}' added.");

        if (provider.Type == ProviderType.ChatGPT)
            await RefreshChatGptModelsAsync(providerId);
    }

    private async Task RefreshChatGptModelsAsync(string? providerId)
    {
        var providers = _providerManager.GetProviders()
            .Where(p => (providerId == null || p.Key == providerId) && p.Value.Enabled &&
                p.Value.Type == ProviderType.ChatGPT)
            .ToArray();

        if (providers.Length == 0)
        {
            _renderer.WriteWarning("No matching enabled ChatGPT provider.");
            return;
        }

        foreach (var (id, provider) in providers)
        {
            if (string.IsNullOrWhiteSpace(provider.CredentialId))
            {
                _renderer.WriteWarning($"ChatGPT authorization is missing for '{id}'.");
                continue;
            }

            var cancellationToken = _renderer.CommandCancellation;
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(TimeSpan.FromSeconds(10));
            try
            {
                var discovered = await _openAiModelService.GetModelsAsync(provider.CredentialId, timeout.Token);
                timeout.Token.ThrowIfCancellationRequested();
                int added = _providerManager.AddDiscoveredChatGptModels(id, provider.CredentialId, discovered);
                _renderer.WriteMessage($"ChatGPT catalog for '{id}': {discovered.Count} available, {added} added.");
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                _renderer.WriteWarning($"ChatGPT model catalog request for '{id}' timed out. Using saved models.");
            }
            catch (Exception ex) when (ex is HttpRequestException or InvalidOperationException or IOException
                or UnauthorizedAccessException or System.Text.Json.JsonException)
            {
                _renderer.WriteWarning($"Could not load ChatGPT models for '{id}': {ex.Message}");
            }
        }
    }

    private async Task EditProviderAsync(string providerId)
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

        if (!await ConfigureCredentialsAsync(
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

        if (!_renderer.Confirm($"Remove provider '{providerId}' and its stored credentials?") ||
            !_providerManager.RemoveProvider(providerId))
        {
            return;
        }

        if (provider.CredentialId != null)
        {
            if (provider.Type == ProviderType.ChatGPT)
            {
                _openAiTokenStore.Remove(provider.CredentialId);
            }
            else
            {
                _credentialStore.Remove(provider.CredentialId);
            }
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

    private async Task<bool> ConfigureCredentialsAsync(
        string providerId,
        ProviderOptions provider,
        ProviderSetupOptions setup)
    {
        var authentication = setup.Authentication;

        if (authentication.Type == AuthenticationType.None)
        {
            return true;
        }

        if (authentication.Type == AuthenticationType.ChatGPT)
        {
            if (provider.CredentialId != null)
            {
                return true;
            }

            _renderer.WriteMessage(
                "Opening ChatGPT authorization...");

            provider.CredentialId =
                await _openAiAuthService.AuthorizeAsync(_renderer.CommandCancellation);

            _renderer.WriteMessage(
                "ChatGPT authorization successful.");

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