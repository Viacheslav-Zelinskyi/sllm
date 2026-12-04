using Microsoft.Extensions.Configuration;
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

        EnsureProvidersFile();

        var configuration = new ConfigurationBuilder()
            .SetBasePath(SllmPaths.DataDirectory)
            .AddJsonFile(
                "providers.json",
                optional: false,
                reloadOnChange: true)
            .Build();

        services.AddSingleton<IConfiguration>(configuration);
        services.Configure<ProvidersOptions>(configuration);

        return services;
    }

    private static void EnsureProvidersFile()
    {
        if (File.Exists(SllmPaths.ProvidersFile))
        {
            return;
        }

        var assembly =
            typeof(ConfigurationServiceExtensions).Assembly;

        using var resource = assembly.GetManifestResourceStream(
            "SLLM.Core.Configuration.Defaults.providers.json");

        if (resource == null)
        {
            throw new InvalidOperationException(
                "Default providers configuration not found.");
        }

        using var file = File.Create(SllmPaths.ProvidersFile);

        resource.CopyTo(file);
    }
}
