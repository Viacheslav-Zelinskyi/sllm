using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SLLM.Core.Configuration;
using SLLM.Core.Factories;
using SLLM.Core.Interfaces;
using SLLM.Core.Services;
using SLLM.Core.Storage;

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

        services.AddSingleton(
            new JsonFileStore<ProvidersOptions>(
                SllmPaths.ProvidersFile));
        services.AddSingleton(
            new JsonFileStore<AppSettings>(
                SllmPaths.SettingsFile));

        return services;
    }

    public static void InitializeCore(
        this IServiceProvider serviceProvider)
    {
        serviceProvider
            .GetRequiredService<ModelManager>()
            .RestoreSelection();
        var factory = serviceProvider
            .GetRequiredService<IDbContextFactory<SllmDbContext>>();

        using var db = factory.CreateDbContext();

        db.Initialize();
    }
}