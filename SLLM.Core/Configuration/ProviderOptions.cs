namespace SLLM.Core.Configuration;

public class ProviderOptions
{
    public string Name { get; set; } = string.Empty;

    public ProviderType Type { get; set; }

    public string BaseUrl { get; set; } = string.Empty;

    public string? CredentialId { get; set; }

    public bool Enabled { get; set; } = true;

    public Dictionary<string, ModelOptions> Models { get; set; }
        = new();

    public string? TemplateId { get; set; }
}