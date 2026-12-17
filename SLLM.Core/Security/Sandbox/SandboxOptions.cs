namespace SLLM.Core.Security.Sandbox;

public sealed class SandboxOptions
{
    public string WorkspacePath { get; }

    public TimeSpan Timeout { get; }

    public long MaxMemoryBytes { get; }

    public int MaxProcesses { get; }

    public int MaxOutputBytes { get; }

    public int? MaxCpuPercent { get; }

    public SandboxOptions(
        string workspacePath,
        TimeSpan? timeout = null,
        long maxMemoryBytes = 512L * 1024 * 1024,
        int maxProcesses = 16,
        int maxOutputBytes = 1024 * 1024,
        int? maxCpuPercent = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(
            workspacePath);

        if (!Path.IsPathFullyQualified(workspacePath))
        {
            throw new ArgumentException(
                "Workspace path must be absolute.",
                nameof(workspacePath));
        }

        var executionTimeout =
            timeout ?? TimeSpan.FromMinutes(1);

        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(
            executionTimeout,
            TimeSpan.Zero);

        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(
            maxMemoryBytes);

        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(
            maxProcesses);

        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(
            maxOutputBytes);

        if (maxCpuPercent is < 1 or > 100)
        {
            throw new ArgumentOutOfRangeException(
                nameof(maxCpuPercent),
                maxCpuPercent,
                "CPU limit must be between 1 and 100 percent.");
        }

        WorkspacePath = Path.GetFullPath(workspacePath);
        Timeout = executionTimeout;
        MaxMemoryBytes = maxMemoryBytes;
        MaxProcesses = maxProcesses;
        MaxOutputBytes = maxOutputBytes;
        MaxCpuPercent = maxCpuPercent;
    }
}