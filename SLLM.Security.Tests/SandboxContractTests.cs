using SLLM.Core.Security.Sandbox;

namespace SLLM.Security.Tests;

public class SandboxContractTests
{
    private static string RootPath =>
        Path.GetTempPath();

    [Fact]
    public void DefaultOptions_HaveResourceLimits()
    {
        var options = new SandboxOptions(RootPath);

        Assert.Equal(
            TimeSpan.FromMinutes(1),
            options.Timeout);

        Assert.Equal(
            512L * 1024 * 1024,
            options.MaxMemoryBytes);

        Assert.Equal(16, options.MaxProcesses);
        Assert.Null(options.MaxCpuPercent);

        Assert.Equal(
            1024 * 1024,
            options.MaxOutputBytes);
    }

    [Fact]
    public void RelativeWorkspacePath_IsRejected()
    {
        Assert.Throws<ArgumentException>(() =>
        {
            _ = new SandboxOptions("workspace");
        });
    }

    [Fact]
    public void ZeroTimeout_IsRejected()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
        {
            _ = new SandboxOptions(
                RootPath,
                timeout: TimeSpan.Zero);
        });
    }

    [Fact]
    public void NegativeMemoryLimit_IsRejected()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
        {
            _ = new SandboxOptions(
                RootPath,
                maxMemoryBytes: -1);
        });
    }

    [Fact]
    public void ZeroProcessLimit_IsRejected()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
        {
            _ = new SandboxOptions(
                RootPath,
                maxProcesses: 0);
        });
    }

    [Fact]
    public void ZeroOutputLimit_IsRejected()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
        {
            _ = new SandboxOptions(
                RootPath,
                maxOutputBytes: 0);
        });
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(0)]
    [InlineData(101)]
    public void InvalidCpuLimit_IsRejected(int cpuPercent)
    {
        Assert.Throws<ArgumentOutOfRangeException>(
            "maxCpuPercent",
            () => new SandboxOptions(RootPath, maxCpuPercent: cpuPercent));
    }

    [Fact]
    public void RelativeExecutablePath_IsRejected()
    {
        Assert.Throws<ArgumentException>(() =>
        {
            _ = new SandboxCommand("worker.exe");
        });
    }

    [Fact]
    public void CommandArguments_AreCopied()
    {
        string[] arguments = ["original"];

        var command = new SandboxCommand(
            Path.Combine(RootPath, "worker"),
            arguments);

        arguments[0] = "modified";

        Assert.Equal(
            "original",
            command.Arguments[0]);
    }

    [Fact]
    public void NullCharacterInArgument_IsRejected()
    {
        Assert.Throws<ArgumentException>(() =>
        {
            _ = new SandboxCommand(
                Path.Combine(RootPath, "worker"),
                ["invalid\0argument"]);
        });
    }

    [Fact]
    public void MissingSandbox_FailsClosed()
    {
        var factory = new SandboxFactory(
            Array.Empty<ISandbox>());

        Assert.Throws<PlatformNotSupportedException>(() =>
        {
            factory.GetRequiredSandbox();
        });
    }
}