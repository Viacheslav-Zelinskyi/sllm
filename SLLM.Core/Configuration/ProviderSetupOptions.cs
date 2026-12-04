namespace SLLM.Core.Configuration;

public class ProviderSetupOptions
{
    public List<ProviderEditableField> EditableFields { get; set; }
        = new();

    public ProviderAuthenticationOptions Authentication { get; set; }
        = new();
}