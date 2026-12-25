using SLLM.Core.Authentication.OpenAI;
using SLLM.Core.Configuration;
using SLLM.Core.Models;
using SLLM.Core.Services;
using SLLM.Core.Storage;
using System.Net;
using System.Text.Json;

namespace SLLM.Security.Tests;

public sealed class ProviderModelTests : IDisposable
{
    private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory("sllm-provider-models-");

    private JsonFileStore<ProvidersOptions> OpenStore() => new(Path.Combine(_root.FullName, "providers.json"));

    [Fact]
    public void AddModel_PersistsNewModelWithoutReplacingConfiguration()
    {
        var manager = SeedProviders();

        manager.AddModel("primary", " vendor/new-model ");

        var reloaded = new ProviderManager(OpenStore(), new ProviderTemplateService()).GetProviders();
        var primary = reloaded["primary"];
        Assert.Equal("Primary", primary.Name);
        Assert.Equal(ProviderType.OpenAICompatible, primary.Type);
        Assert.Equal("https://example.test/v1", primary.BaseUrl);
        Assert.Equal("primary-credential", primary.CredentialId);
        Assert.Equal("openai-compatible", primary.TemplateId);
        Assert.True(primary.Enabled);
        Assert.Equal(2, primary.Models.Count);
        Assert.Equal("Existing model", primary.Models["existing"].Name);
        Assert.Equal(4096, primary.Models["existing"].ContextWindow);
        Assert.Equal("vendor/new-model", primary.Models["vendor/new-model"].Name);
        Assert.Equal("Other model", Assert.Single(reloaded["other"].Models).Value.Name);
        Assert.Empty(reloaded["disabled"].Models);
    }

    [Fact]
    public void AddModel_RejectsInvalidChangesWithoutSaving()
    {
        var manager = SeedProviders();
        string path = Path.Combine(_root.FullName, "providers.json");
        string original = File.ReadAllText(path);

        Assert.Throws<ArgumentException>(() => manager.AddModel("primary", "  "));
        Assert.Throws<ArgumentException>(() => manager.AddModel("primary", "two words"));
        Assert.Throws<InvalidOperationException>(() => manager.AddModel("primary", " existing "));
        Assert.Throws<InvalidOperationException>(() => manager.AddModel("disabled", "new-model"));
        Assert.Throws<KeyNotFoundException>(() => manager.AddModel("missing", "new-model"));

        Assert.Equal(original, File.ReadAllText(path));
    }

    [Fact]
    public async Task DiscoverChatGptModels_UsesAccountCatalogAndPreservesSavedModels()
    {
        var manager = SeedProviders();
        manager.AddProvider("chatgpt", "openai-chatgpt", new ProviderOptions
        {
            Type = ProviderType.ChatGPT,
            CredentialId = "chatgpt-credential",
            Models = { ["saved"] = new() { Name = "Custom name", ContextWindow = 4096 } }
        });

        using var http = new HttpClient(new CatalogHandler("""
            {"models":[
                {"slug":"saved","display_name":"Server name","visibility":"list"},
                {"slug":"gpt-6.2-sol","display_name":"Sol","visibility":"list",
                 "context_window":128000,"input_modalities":["text","image"],
                 "default_reasoning_level":"medium","supported_reasoning_levels":[{"effort":"medium"}]},
                {"slug":"hidden","visibility":"hide"},
                {"slug":"bad id","visibility":"list"}
            ]}
            """));
        var models = await CreateCatalogService(http).GetModelsAsync("chatgpt-credential");
        Assert.Equal(new[] { "saved", "gpt-6.2-sol" }, models.Keys);
        Assert.False(models["saved"].Capabilities.Tools);
        Assert.Throws<InvalidOperationException>(() =>
            manager.AddDiscoveredChatGptModels("chatgpt", "different-credential", models));
        Assert.Equal(1, manager.AddDiscoveredChatGptModels("chatgpt", "chatgpt-credential", models));
        Assert.Equal(0, manager.AddDiscoveredChatGptModels("chatgpt", "chatgpt-credential", models));

        var reloaded = new ProviderManager(OpenStore(), new ProviderTemplateService());
        var saved = reloaded.GetProvider("chatgpt")!.Models;
        Assert.Equal("Custom name", saved["saved"].Name);
        Assert.Equal(4096, saved["saved"].ContextWindow);
        var sol = saved["gpt-6.2-sol"];
        Assert.Equal("Sol", sol.Name);
        Assert.Equal(128000, sol.ContextWindow);
        Assert.Equal(ReasoningEffort.Medium, sol.DefaultEffort);
        Assert.True(sol.Capabilities.Vision);
        Assert.True(sol.Capabilities.Tools);
        Assert.Single(reloaded.GetProvider("primary")!.Models);
    }

    [Fact]
    public async Task DiscoverChatGptModels_EnablesKnownToolsWithoutOverridingSavedOptOut()
    {
        var manager = SeedProviders();
        manager.AddProvider("chatgpt", "openai-chatgpt", new ProviderOptions
        {
            Type = ProviderType.ChatGPT,
            CredentialId = "chatgpt-credential",
            Models = { ["gpt-6.2-sol"] = new() { Name = "My Sol", ContextWindow = 4096 } }
        });

        using var http = new HttpClient(new CatalogHandler("""
            {"models":[
                {"slug":"gpt-6.2-sol","visibility":"list"},
                {"slug":"gpt-6.3-astra","visibility":"list"},
                {"slug":"gpt-6-luna","visibility":"list"},
                {"slug":"gpt-6-unverified","visibility":"list"}
            ]}
            """));
        var models = await CreateCatalogService(http).GetModelsAsync("chatgpt-credential");
        Assert.True(models["gpt-6.2-sol"].Capabilities.Tools);
        Assert.Equal(3, manager.AddDiscoveredChatGptModels("chatgpt", "chatgpt-credential", models));
        var saved = manager.GetProvider("chatgpt")!.Models;
        Assert.False(saved["gpt-6.2-sol"].Capabilities.Tools);
        Assert.True(saved["gpt-6.3-astra"].Capabilities.Tools);
        Assert.True(saved["gpt-6-luna"].Capabilities.Tools);
        Assert.False(saved["gpt-6-unverified"].Capabilities.Tools);

        manager.SetModelTools("chatgpt", "gpt-6.2-sol", true);
        var sol = manager.GetProvider("chatgpt")!.Models["gpt-6.2-sol"];
        Assert.True(sol.Capabilities.Tools);
        Assert.False(sol.Capabilities.Streaming);
        Assert.Equal("My Sol", sol.Name);
        Assert.Equal(4096, sol.ContextWindow);

        manager.SetModelTools("chatgpt", "gpt-6.2-sol", false);
        Assert.Equal(0, manager.AddDiscoveredChatGptModels("chatgpt", "chatgpt-credential", models));
        Assert.False(manager.GetProvider("chatgpt")!.Models["gpt-6.2-sol"].Capabilities.Tools);
    }

    [Fact]
    public async Task DiscoverChatGptModels_RejectsNonAccountCatalog()
    {
        using var http = new HttpClient(new CatalogHandler("""{"object":"list","data":[]}"""));
        await Assert.ThrowsAsync<JsonException>(() =>
            CreateCatalogService(http).GetModelsAsync("chatgpt-credential"));
    }

    private OpenAiModelService CreateCatalogService(HttpClient http)
    {
        var tokens = new OpenAiTokenStore(new MemoryCredentialStore());
        tokens.Save("chatgpt-credential", new OpenAiAuthSession
        {
            ClientId = "test-client", Subject = "test-subject", AccessToken = "test-access",
            RefreshToken = "test-refresh", IdToken = "test-id", ExpiresAt = DateTimeOffset.UtcNow.AddHours(1),
            Scopes = ["chatgpt.tokens.use.direct"]
        });
        return new OpenAiModelService(http, new OpenAiAuthService(http,
            new JsonFileStore<AppSettings>(Path.Combine(_root.FullName, "settings.json")),
            new OpenAiTokenValidator(http), tokens));
    }

    private sealed class CatalogHandler(string body) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Assert.Equal(HttpMethod.Get, request.Method);
            Assert.Equal(new Uri("https://api.openai.com/v1/models"), request.RequestUri);
            Assert.Equal("Bearer test-access", request.Headers.Authorization?.ToString());
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body) });
        }
    }

    private ProviderManager SeedProviders()
    {
        var store = OpenStore();
        store.Save(new ProvidersOptions
        {
            Providers =
            {
                ["primary"] = new()
                {
                    Name = "Primary",
                    Type = ProviderType.OpenAICompatible,
                    BaseUrl = "https://example.test/v1",
                    CredentialId = "primary-credential",
                    TemplateId = "openai-compatible",
                    Models = { ["existing"] = new() { Name = "Existing model", ContextWindow = 4096 } }
                },
                ["other"] = new() { Models = { ["other-model"] = new() { Name = "Other model" } } },
                ["disabled"] = new() { Enabled = false }
            }
        });
        return new ProviderManager(store, new ProviderTemplateService());
    }

    public void Dispose() => _root.Delete(recursive: true);
}