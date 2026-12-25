using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SLLM.Core.Authentication.OpenAI;
using SLLM.Core.Configuration;
using SLLM.Core.Factories;
using SLLM.Core.Interfaces;
using SLLM.Core.Security;
using SLLM.Core.Security.FileSystem;
using SLLM.Core.Security.Sandbox;
using SLLM.Core.Services;
using SLLM.Core.Storage;
using SLLM.Core.Tools.BuiltIn;
using SLLM.Core.Tools.Interfaces;
using SLLM.Core.Tools.Services;
using SLLM.Core.Workspaces;

namespace SLLM.Core.Extensions;

public static class CoreServiceExtensions
{
    public static IServiceCollection AddCore(
        this IServiceCollection services)
    {
        services.AddCoreConfiguration();

        services.AddDbContextFactory<SllmDbContext>(options =>
            options.UseSqlite(
                $"Data Source={SllmPaths.DbFile}"));

        services.AddSingleton<HttpClient>();

        if (OperatingSystem.IsWindows())
        {
            services.AddSingleton<
                ICredentialStore,
                WindowsCredentialStore>();
            services.AddSingleton<IFileSystemInspector,
                WindowsFileSystemInspector>();
            services.AddSingleton<WorkspaceBoundary>();
            services.AddSingleton<ISecureFileSystem,
                WindowsSecureFileSystem>();
        }
        else if (OperatingSystem.IsLinux())
        {
            services.AddSingleton<ICredentialStore, LinuxCredentialStore>();
        }
        else
        {
            services.AddSingleton<
                ICredentialStore,
                MemoryCredentialStore>();
        }

        services.AddSingleton<ProviderManager>();
        services.AddSingleton<ModelManager>();
        services.AddSingleton<LlmClientFactory>();
        services.AddSingleton<ChatService>();
        services.AddSingleton<SessionManager>();
        services.AddSingleton<ProviderTemplateService>();
        services.AddSingleton<GenerationSettingsManager>();
        services.AddSingleton<WorkspaceManager>();
        services.AddSingleton<TemporaryWorkspaceRecovery>();

        services.AddSingleton<IFileSystemInspector>(_ =>
        {
            if (OperatingSystem.IsWindows())
            {
                return new WindowsFileSystemInspector();
            }

            if (OperatingSystem.IsLinux())
            {
                return new LinuxFileSystemInspector();
            }

            throw new PlatformNotSupportedException(
                "Filesystem inspection is not supported " +
                "on this operating system.");
        });

        services.AddSingleton<WorkspaceBoundary>();
        services.AddSingleton<SandboxFactory>();

        services.AddSingleton<OpenAiTokenValidator>();
        services.AddSingleton<OpenAiAuthService>();
        services.AddSingleton<OpenAiTokenStore>();
        services.AddSingleton<OpenAiModelService>();

        services.AddSingleton(
            new JsonFileStore<ProvidersOptions>(
                SllmPaths.ProvidersFile));
        services.AddSingleton(
            new JsonFileStore<AppSettings>(
                SllmPaths.SettingsFile));

        services.AddSingleton<ITool, ReadFileTool>();
        services.AddSingleton<ITool, CreateFileTool>();
        services.AddSingleton<ITool, EditFileTool>();
        services.AddSingleton<ToolRegistry>();
        services.AddSingleton<ToolExecutor>();

        return services;
    }

    public static void InitializeCore(
        this IServiceProvider serviceProvider)
    {
        var settingsStore = serviceProvider
            .GetRequiredService<JsonFileStore<AppSettings>>();

        var settings = settingsStore.Load();

        if (string.IsNullOrWhiteSpace(settings.HostId))
        {
            settings.HostId = $"urn:uuid:{Guid.NewGuid()}";

            settingsStore.Save(settings);
        }

        serviceProvider
            .GetRequiredService<ModelManager>()
            .RestoreSelection();
        var factory = serviceProvider
            .GetRequiredService<IDbContextFactory<SllmDbContext>>();

        using var db = factory.CreateDbContext();

        db.Initialize();
    }
}