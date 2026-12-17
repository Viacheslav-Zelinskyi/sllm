namespace SLLM.Core.Security.Sandbox;

public interface ISandbox
{
    SandboxPlatform Platform { get; }

    Task<SandboxResult> RunAsync(
        SandboxCommand command,
        SandboxOptions options,
        CancellationToken cancellationToken = default);
}