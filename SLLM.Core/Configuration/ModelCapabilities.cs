namespace SLLM.Core.Configuration;

public class ModelCapabilities
{
    public bool Streaming { get; set; }

    public bool Tools { get; set; }

    public bool Vision { get; set; }

    public bool Thinking { get; set; }

    public bool StructuredOutput { get; set; }
}