namespace SLLM.Core.Security.Sandbox;

public sealed record SandboxResult(
    int? ExitCode,
    string StandardOutput,
    string StandardError,
    SandboxExitReason Reason,
    TimeSpan Duration)
{
    public bool IsSuccess =>
        Reason == SandboxExitReason.Exited &&
        ExitCode == 0;
}