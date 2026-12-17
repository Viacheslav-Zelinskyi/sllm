using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;

namespace SLLM.Security.Tests;

public sealed class WindowsJobCrashTests
{
    private const string ReadyPrefix = "JOB_READY:";
    private const int ExitTimeoutMilliseconds = 5000;

    [Fact]
    public async Task HostKilled_ChildProcessIsTerminated()
    {
        if (!OperatingSystem.IsWindows())
            return;

        string workspace = Directory.CreateTempSubdirectory(
            "SLLM-JobCrash-").FullName;
        Process? host = null;
        Process? child = null;

        try
        {
            host = StartHost(workspace);
            using var readyTimeout = new CancellationTokenSource(
                TimeSpan.FromSeconds(10));

            string? response = await host.StandardOutput.ReadLineAsync(
                readyTimeout.Token);

            Assert.NotNull(response);
            Assert.StartsWith(ReadyPrefix, response);
            Assert.True(
                int.TryParse(
                    response.AsSpan(ReadyPrefix.Length),
                    NumberStyles.None,
                    CultureInfo.InvariantCulture,
                    out int childPid) && childPid > 0,
                $"Invalid child process identifier in '{response}'.");

            child = Process.GetProcessById(childPid);

            // Hold the process handle across host termination so PID reuse
            // cannot affect the exit observations.
            _ = child.SafeHandle;

            Assert.False(host.HasExited, "Test host exited before Kill.");
            Assert.False(child.HasExited, "Child exited before host termination.");

            // Killing the tree would hide a failure of kill-on-close.
            host.Kill(entireProcessTree: false);

            Assert.True(
                host.WaitForExit(ExitTimeoutMilliseconds),
                "Test host survived termination.");
            Assert.True(
                child.WaitForExit(ExitTimeoutMilliseconds),
                "Child survived host termination.");

            Assert.NotEqual(30, host.ExitCode);
            Assert.NotEqual(99, host.ExitCode);
            Assert.NotEqual(20, child.ExitCode);
        }
        finally
        {
            using (host)
            using (child)
            {
                try
                {
                    StopProcess(host);
                }
                finally
                {
                    StopProcess(child);
                }
            }

            Directory.Delete(workspace, recursive: true);
        }
    }

    private static Process StartHost(string workspace)
    {
        string dotnetPath = Path.GetFullPath(Path.Combine(
            RuntimeEnvironment.GetRuntimeDirectory(),
            "..", "..", "..", "dotnet.exe"));
        string workerPath = Path.Combine(
            AppContext.BaseDirectory,
            "SandboxWorker",
            "SLLM.Security.TestWorker.dll");

        Assert.True(File.Exists(dotnetPath), $".NET host not found: {dotnetPath}");
        Assert.True(File.Exists(workerPath), $"Test worker not found: {workerPath}");

        var startInfo = new ProcessStartInfo
        {
            FileName = dotnetPath,
            WorkingDirectory = workspace,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true
        };

        startInfo.ArgumentList.Add(workerPath);
        startInfo.ArgumentList.Add("hold-sandbox-job");
        startInfo.ArgumentList.Add(workspace);

        return Process.Start(startInfo)
            ?? throw new InvalidOperationException("Could not start test host.");
    }

    private static void StopProcess(Process? process)
    {
        if (process is null || process.HasExited)
            return;

        process.Kill(entireProcessTree: false);

        if (!process.WaitForExit(ExitTimeoutMilliseconds))
        {
            throw new TimeoutException(
                $"Test process {process.Id} survived emergency cleanup.");
        }
    }
}