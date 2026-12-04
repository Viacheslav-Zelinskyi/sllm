namespace SLLM.Core.Configuration;

public class ProviderTemplate
{
    public ProviderOptions Configuration { get; set; } = new();

    public ProviderSetupOptions Setup { get; set; } = new();
}