using SLLM.Core.Security.Sandbox;
using SLLM.Core.Security.Sandbox.Windows;
using System.Diagnostics;
using System.Runtime.Versioning;

namespace SLLM.Security.Tests;

public class WindowsJobTests
{
    [Fact]
    public void CreateJob_AppliesResourceLimits()
    {
        if (!OperatingSystem.IsWindows())
            return;

        var options = new SandboxOptions(
            Path.GetTempPath(),
            maxMemoryBytes: 256L * 1024 * 1024,
            maxProcesses: 4);

        using var job = WindowsJob.Create(options);

        var information = job.GetLimitInformation();

        Assert.Equal(
            4u,
            information.BasicLimitInformation
                .ActiveProcessLimit);

        Assert.Equal(
            (nuint)(256L * 1024 * 1024),
            information.JobMemoryLimit);
    }

    [Fact]
    public void CreateJob_EnablesKillOnClose()
    {
        if (!OperatingSystem.IsWindows())
            return;

        using var job = WindowsJob.Create(
            new SandboxOptions(Path.GetTempPath()));

        var information = job.GetLimitInformation();

        uint flags =
            information.BasicLimitInformation.LimitFlags;

        Assert.NotEqual(
            0u,
            flags & WindowsJobNative
                .JobObjectLimitKillOnJobClose);
    }

    [Fact]
    public void CreateJob_EnablesProcessAndMemoryLimits()
    {
        if (!OperatingSystem.IsWindows())
            return;

        using var job = WindowsJob.Create(
            new SandboxOptions(Path.GetTempPath()));

        var information = job.GetLimitInformation();

        uint flags =
            information.BasicLimitInformation.LimitFlags;

        Assert.NotEqual(
            0u,
            flags & WindowsJobNative
                .JobObjectLimitActiveProcess);

        Assert.NotEqual(
            0u,
            flags & WindowsJobNative
                .JobObjectLimitJobMemory);
    }

    [Theory]
    [InlineData(1, 100u)]
    [InlineData(25, 2500u)]
    [InlineData(50, 5000u)]
    [InlineData(100, 10000u)]
    public void CreateJob_ConfiguresCpuHardCap(int cpuPercent, uint expectedRate)
    {
        if (!OperatingSystem.IsWindows())
            return;

        using var job = WindowsJob.Create(
            new SandboxOptions(Path.GetTempPath(), maxCpuPercent: cpuPercent));

        var information = job.GetCpuRateInformation();
        Assert.Equal(
            WindowsJobNative.JobObjectCpuRateControlEnable |
            WindowsJobNative.JobObjectCpuRateControlHardCap,
            information.ControlFlags);
        Assert.Equal(expectedRate, information.CpuRate);
    }

    [Fact]
    public void DisposeJob_TerminatesAssignedProcess()
    {
        if (!OperatingSystem.IsWindows())
            return;

        using var process = StartTrustedProcess();

        try
        {
            using (var job = WindowsJob.Create(
                new SandboxOptions(Path.GetTempPath())))
            {
                job.AssignProcess(process.SafeHandle);

                Assert.False(process.HasExited);
            }

            Assert.True(
                process.WaitForExit(5000),
                "Process survived closing the job.");
        }
        finally
        {
            EnsureTerminated(process);
        }
    }

    [Fact]
    public void DisposeJob_TerminatesAllAssignedProcesses()
    {
        if (!OperatingSystem.IsWindows())
            return;

        using var first = StartTrustedProcess();

        try
        {
            using var second = StartTrustedProcess();

            try
            {
                using (var job = WindowsJob.Create(
                    new SandboxOptions(Path.GetTempPath())))
                {
                    job.AssignProcess(first.SafeHandle);

                    job.AssignProcess(second.SafeHandle);

                    Assert.False(first.HasExited);
                    Assert.False(second.HasExited);
                }

                Assert.True(first.WaitForExit(5000));
                Assert.True(second.WaitForExit(5000));
            }
            finally
            {
                EnsureTerminated(second);
            }
        }
        finally
        {
            EnsureTerminated(first);
        }
    }

    [Fact]
    public void TerminateJob_TerminatesAssignedProcess()
    {
        if (!OperatingSystem.IsWindows())
            return;

        using var process = StartTrustedProcess();

        try
        {
            using var job = WindowsJob.Create(
                new SandboxOptions(Path.GetTempPath()));

            job.AssignProcess(process.SafeHandle);

            job.Terminate(42);

            Assert.True(process.WaitForExit(5000));

            Assert.Equal(42, process.ExitCode);
        }
        finally
        {
            EnsureTerminated(process);
        }
    }

    [Fact]
    public void DisposedJob_RejectsOperations()
    {
        if (!OperatingSystem.IsWindows())
            return;

        using var job = WindowsJob.Create(
            new SandboxOptions(Path.GetTempPath()));

        job.Dispose();

        Assert.Throws<ObjectDisposedException>(() =>
        {
            if (OperatingSystem.IsWindows())
            {
                job.Terminate();
            }
        });
    }

    [SupportedOSPlatform("windows")]
    private static Process StartTrustedProcess()
    {
        string executablePath = Path.Combine(
            Environment.SystemDirectory,
            "cmd.exe");

        var startInfo = new ProcessStartInfo
        {
            FileName = executablePath,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };

        startInfo.ArgumentList.Add("/d");
        startInfo.ArgumentList.Add("/q");
        startInfo.ArgumentList.Add("/k");

        return Process.Start(startInfo)
            ?? throw new InvalidOperationException(
                "Failed to start test process.");
    }

    private static void EnsureTerminated(Process process)
    {
        if (!process.HasExited)
        {
            process.Kill(entireProcessTree: true);

            if (!process.WaitForExit(5000))
            {
                throw new TimeoutException(
                    "Failed to terminate test process.");
            }
        }
    }
}