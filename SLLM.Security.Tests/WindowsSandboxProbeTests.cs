using SLLM.Core.Security.Sandbox.Windows;

namespace SLLM.Security.Tests;

public class WindowsSandboxProbeTests : IDisposable
{
    private readonly string _root =
        Directory.CreateTempSubdirectory(
            "SLLM-SandboxProbe-").FullName;

    [Fact]
    public void Probe_RunsInsideExpectedContainerAndJob()
    {
        if (!OperatingSystem.IsWindows())
            return;

        using var container =
            WindowsAppContainer.Create();

        string workspace = WindowsWorkspaceAcl.Create(
            _root,
            container);

        int exitCode = WindowsSandboxProbe.Run(
            container,
            workspace);

        Assert.Equal(42, exitCode);
    }

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(
                _root,
                recursive: true);
        }
    }
}