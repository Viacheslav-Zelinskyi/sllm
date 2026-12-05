using System.Text.Json;
using System.Text.Json.Serialization;

namespace SLLM.Core.Storage;

public class JsonFileStore<T> where T : class
{
    private readonly string _path;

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

    public JsonFileStore(string path)
    {
        _path = path;
    }

    public T Load()
    {
        using var stream = File.OpenRead(_path);

        return JsonSerializer.Deserialize<T>(stream, JsonOptions)
            ?? throw new InvalidOperationException(
                $"Invalid configuration: {_path}");
    }

    public void Save(T configuration)
    {
        string tempPath = $"{_path}.{Guid.NewGuid():N}.tmp";

        try
        {
            using (var stream = File.Create(tempPath))
            {
                JsonSerializer.Serialize(
                    stream, configuration, JsonOptions);
            }

            File.Move(tempPath, _path, overwrite: true);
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