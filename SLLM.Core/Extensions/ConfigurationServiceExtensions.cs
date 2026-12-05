using Microsoft.Extensions.DependencyInjection;
using SLLM.Core.Configuration;
using SLLM.Core.Storage;

namespace SLLM.Core.Extensions;

public static class ConfigurationServiceExtensions
{
    public static IServiceCollection AddCoreConfiguration(
        this IServiceCollection services)
    {
        SllmPaths.Initialize();

        EnsureConfigurationFile(SllmPaths.ProvidersFile);
        EnsureConfigurationFile(SllmPaths.SettingsFile);

        services.AddSingleton(
            new JsonFileStore<ProvidersOptions>(
                SllmPaths.ProvidersFile));

        services.AddSingleton(
            new JsonFileStore<AppSettings>(
                SllmPaths.SettingsFile));

        return services;
    }

    private static void EnsureConfigurationFile(string path)
    {
        if (File.Exists(path))
        {
            return;
        }

        string fileName = Path.GetFileName(path);

        var assembly =
            typeof(ConfigurationServiceExtensions).Assembly;

        using var resource = assembly.GetManifestResourceStream(
            $"SLLM.Core.Configuration.Defaults.{fileName}")
            ?? throw new InvalidOperationException(
                $"Default configuration '{fileName}' not found.");

        using var file = File.Create(path);

        resource.CopyTo(file);
    }
}