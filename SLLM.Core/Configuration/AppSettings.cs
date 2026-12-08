using System.Text.Json.Serialization;

namespace SLLM.Core.Configuration;

public class AppSettings
{
    public LastSelectedModelConfig? LastSelectedModel { get; set; }

    public string? HostId { get; set; }

}

public readonly struct LastSelectedModelConfig
{
    [JsonConstructor]
    public LastSelectedModelConfig(string providerId, string modelId)
    {
        ProviderId = providerId;
        ModelId = modelId;
    }

    public string ProviderId { get; }

    public string ModelId { get; }
}
