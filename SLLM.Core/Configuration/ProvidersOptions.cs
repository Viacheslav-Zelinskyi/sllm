namespace SLLM.Core.Configuration;

public class ProvidersOptions
{
    public Dictionary<string, ProviderOptions> Providers { get; set; }
        = new();
}