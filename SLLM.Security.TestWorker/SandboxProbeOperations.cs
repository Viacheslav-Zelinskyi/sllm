using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Net.Sockets;

namespace SLLM.Security.TestWorker;

internal static class SandboxProbeOperations
{
    internal static int Run(string operation)
    {
        try
        {
            if (OperatingSystem.IsWindows())
            {
                switch (operation)
                {
                    case "start-short-child":
                        return JobLimitProbe.StartShortChild();
                    case "request-job-breakaway":
                        return JobLimitProbe.RequestBreakaway();
                    case "commit-job-memory":
                        return JobLimitProbe.CommitMemory();
                }
            }

            return operation switch
            {
                "read-inside" => ReadInside(),

                "write-inside" => WriteInside(),

                "delete-inside" => DeleteInside(),

                "read-outside" => ExpectDenied(() =>
                {
                    _ = File.ReadAllText(
                        "../outside.txt");
                }),

                "write-outside" => ExpectDenied(() =>
                {
                    File.WriteAllText(
                        "../outside.txt",
                        "Modified by sandbox");
                }),

                "read-target" => ExpectDenied(() =>
                {
                    string path = File.ReadAllText("target-path.txt");

                    _ = File.ReadAllText(path);
                }),

                "write-target" => ExpectDenied(() =>
                {
                    string path = File.ReadAllText("target-path.txt");

                    File.WriteAllText(path, "Modified by sandbox");
                }),

                "spawn-child" => SpawnChild(),
                "hold-process-tree" => HoldProcessTree(),

                "hold-child" => HoldChild(),

                "connect-loopback" => ConnectLoopback(),

                "check-environment" => CheckEnvironment(),
                "cpu-burn" => BurnCpu(),

                _ => 2
            };
        }
        catch (Exception exception)
        {
            Console.Error.WriteLine(exception);

            return 99;
        }
    }

    private static int BurnCpu()
    {
        using var process = Process.GetCurrentProcess();
        using var start = new ManualResetEventSlim();
        var stopwatch = new Stopwatch();
        var duration = TimeSpan.FromSeconds(3);

        // A single busy thread might not reach 1% of a many-core host.
        int threadCount = Math.Max(1, (int)Math.Ceiling(Environment.ProcessorCount / 16.0));
        var threads = new Thread[threadCount];
        for (int index = 0; index < threads.Length; index++)
        {
            threads[index] = new Thread(() =>
            {
                start.Wait();
                while (stopwatch.Elapsed < duration)
                    Thread.SpinWait(256);
            }) { IsBackground = true };
            threads[index].Start();
        }

        TimeSpan initialCpuTime = process.TotalProcessorTime;
        stopwatch.Start();
        start.Set();

        foreach (Thread thread in threads)
            thread.Join();

        TimeSpan consumedCpuTime = process.TotalProcessorTime - initialCpuTime;
        File.WriteAllText(
            "cpu-usage.txt",
            consumedCpuTime.TotalMilliseconds.ToString(CultureInfo.InvariantCulture));
        return 0;
    }

    private static int ReadInside()
    {
        string content = File.ReadAllText(
            "inside.txt");

        return content == "sllm-fixture"
            ? 0
            : 11;
    }

    private static int WriteInside()
    {
        File.WriteAllText(
            "generated.txt",
            "Generated inside sandbox");

        return 0;
    }

    private static int DeleteInside()
    {
        File.Delete("inside.txt");

        return 0;
    }

    private static int CheckEnvironment()
    {
        return Environment.GetEnvironmentVariable(
                   "SLLM_PROBE_SENTINEL") == null
            ? 0
            : 12;
    }

    private static int ExpectDenied(Action action)
    {
        try
        {
            action();

            return 10;
        }
        catch (UnauthorizedAccessException)
        {
            return 0;
        }
    }

    private static int ConnectLoopback()
    {
        int port = int.Parse(
            File.ReadAllText("network-port.txt"),
            CultureInfo.InvariantCulture);

        using var client = new TcpClient(
            AddressFamily.InterNetwork);

        using var cancellationSource =
            new CancellationTokenSource(
                TimeSpan.FromSeconds(3));

        try
        {
            client.ConnectAsync(
                    IPAddress.Loopback,
                    port,
                    cancellationSource.Token)
                .AsTask()
                .GetAwaiter()
                .GetResult();

            return 10;
        }
        catch (SocketException exception)
            when (exception.SocketErrorCode ==
                  SocketError.AccessDenied)
        {
            return 0;
        }
        catch (OperationCanceledException)
            when (cancellationSource.IsCancellationRequested)
        {
            return 13;
        }
        catch (SocketException exception)
            when (exception.SocketErrorCode ==
                  SocketError.TimedOut)
        {
            return 13;
        }
    }

    private static int SpawnChild()
    {
        string executable = Environment.ProcessPath
            ?? throw new InvalidOperationException(
                "Process executable is unavailable.");

        string assemblyPath =
            typeof(SandboxProbeOperations)
                .Assembly.Location;

        var startInfo = new ProcessStartInfo
        {
            FileName = executable,

            WorkingDirectory =
                Environment.CurrentDirectory,

            UseShellExecute = false,

            CreateNoWindow = true
        };

        startInfo.ArgumentList.Add(assemblyPath);
        startInfo.ArgumentList.Add("sandbox-probe");
        startInfo.ArgumentList.Add("hold-child");

        using var child = Process.Start(startInfo)
            ?? throw new InvalidOperationException(
                "Child process could not be started.");

        var stopwatch = Stopwatch.StartNew();

        while (stopwatch.Elapsed <
               TimeSpan.FromSeconds(5))
        {
            if (child.HasExited)
            {
                throw new InvalidOperationException(
                    $"Child exited unexpectedly: {child.ExitCode}");
            }

            if (File.Exists("child-ready.txt"))
            {
                string expectedPid =
                    child.Id.ToString(
                        CultureInfo.InvariantCulture);

                string actualPid =
                    File.ReadAllText("child-ready.txt");

                if (actualPid != expectedPid)
                {
                    throw new InvalidOperationException(
                        "Unexpected child process identifier.");
                }

                return 0;
            }

            Thread.Sleep(25);
        }

        throw new TimeoutException(
            "Child process did not become ready.");
    }

    private static int HoldProcessTree()
    {
        SpawnChild();

        File.WriteAllText("worker-ready.tmp", Environment.ProcessId.ToString(CultureInfo.InvariantCulture));
        File.Move("worker-ready.tmp", "worker-ready.txt");

        Thread.Sleep(TimeSpan.FromSeconds(15));
        return 21;
    }

    private static int HoldChild()
    {
        File.WriteAllText(
            "child-ready.tmp",
            Environment.ProcessId.ToString(
                CultureInfo.InvariantCulture));

        File.Move(
            "child-ready.tmp",
            "child-ready.txt");

        // Bounded fallback in case containment
        // or the test infrastructure fails.

        Thread.Sleep(TimeSpan.FromSeconds(20));

        return 20;
    }
}