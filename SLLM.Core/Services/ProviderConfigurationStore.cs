using SLLM.Core.Configuration;
using SLLM.Core.Storage;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace SLLM.Core.Services;

public class ProviderConfigurationStore
{
    private static readonly JsonSerializerOptions JsonOptions =
        new()
        {
            WriteIndented = true,
            PropertyNameCaseInsensitive = true,
            Converters =
            {
                new JsonStringEnumConverter()
            }
        };

    public ProvidersOptions Load()
    {
        using var stream = File.OpenRead(SllmPaths.ProvidersFile);

        return JsonSerializer.Deserialize<ProvidersOptions>(
            stream, JsonOptions)
            ?? throw new InvalidOperationException(
                "Invalid providers configuration.");
    }

    public void Save(ProvidersOptions options)
    {
        string tempPath = $"{SllmPaths.ProvidersFile}.{Guid.NewGuid():N}.tmp";

        try
        {
            using (var stream = File.Create(tempPath))
            {
                JsonSerializer.Serialize(
                    stream, options, JsonOptions);
            }

            File.Move(tempPath, SllmPaths.ProvidersFile, overwrite: true);
        }
        finally
        {
            if (File.Exists(tempPath))
            {
                File.Delete(tempPath);
            }
        }
    }
}