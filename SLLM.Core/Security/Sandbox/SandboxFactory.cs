namespace SLLM.Core.Security.Sandbox;

public sealed class SandboxFactory
{
    private readonly IReadOnlyDictionary<
        SandboxPlatform, ISandbox> _sandboxes;

    public SandboxFactory(
        IEnumerable<ISandbox> sandboxes)
    {
        _sandboxes = sandboxes.ToDictionary(
            sandbox => sandbox.Platform);
    }

    public ISandbox GetRequiredSandbox()
    {
        var platform = GetCurrentPlatform();

        if (!_sandboxes.TryGetValue(
                platform, out var sandbox))
        {
            throw new PlatformNotSupportedException(
                $"No sandbox available for {platform}.");
        }

        return sandbox;
    }

    private static SandboxPlatform GetCurrentPlatform()
    {
        if (OperatingSystem.IsWindows())
        {
            return SandboxPlatform.Windows;
        }

        if (OperatingSystem.IsLinux())
        {
            return SandboxPlatform.Linux;
        }

        throw new PlatformNotSupportedException(
            "Sandbox is not supported on this platform.");
    }
}