using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using SLLM.Core.Security.Sandbox;
using SLLM.Core.Security.Sandbox.Windows;

namespace SLLM.Security.TestWorker;

[SupportedOSPlatform("windows")]
internal static class JobCrashProbe
{
    public static int Run(string workspacePath)
    {
        using var job = WindowsJob.Create(
            new SandboxOptions(workspacePath));

        using var child = StartChild(workspacePath);

        // Post-launch assignment is only for this trusted test worker.
        job.AssignProcess(child.SafeHandle);

        if (!WindowsProcessNative.IsProcessInJob(
                child.SafeHandle,
                job.Handle,
                out bool assigned))
        {
            throw new Win32Exception(Marshal.GetLastWin32Error());
        }

        if (!assigned)
        {
            throw new InvalidOperationException(
                "Child process is not assigned to the job.");
        }

        WaitForChild(workspacePath, child);

        Console.WriteLine(FormattableString.Invariant(
            $"JOB_READY:{child.Id}"));
        Console.Out.Flush();

        // Bound the host lifetime if the runner never reaches Kill.
        Thread.Sleep(TimeSpan.FromSeconds(30));
        return 30;
    }

    private static Process StartChild(string workspacePath)
    {
        string executable = Environment.ProcessPath
            ?? throw new InvalidOperationException(
                "Process executable is unavailable.");

        var startInfo = new ProcessStartInfo
        {
            FileName = executable,
            WorkingDirectory = workspacePath,
            UseShellExecute = false,
            CreateNoWindow = true
        };

        startInfo.ArgumentList.Add(typeof(JobCrashProbe).Assembly.Location);
        startInfo.ArgumentList.Add("sandbox-probe");
        startInfo.ArgumentList.Add("hold-child");

        return Process.Start(startInfo)
            ?? throw new InvalidOperationException(
                "Could not create child process.");
    }

    private static void WaitForChild(string workspacePath, Process child)
    {
        string markerPath = Path.Combine(workspacePath, "child-ready.txt");
        string expectedPid = child.Id.ToString(CultureInfo.InvariantCulture);
        var stopwatch = Stopwatch.StartNew();

        while (stopwatch.Elapsed < TimeSpan.FromSeconds(5))
        {
            if (child.HasExited)
            {
                throw new InvalidOperationException(
                    $"Child exited before becoming ready: {child.ExitCode}");
            }

            if (File.Exists(markerPath))
            {
                if (File.ReadAllText(markerPath) != expectedPid)
                {
                    throw new InvalidOperationException(
                        "Unexpected child process identifier.");
                }

                return;
            }

            Thread.Sleep(25);
        }

        throw new TimeoutException("Child process did not become ready.");
    }
}