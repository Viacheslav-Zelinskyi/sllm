using SLLM.Core.Security.Sandbox;
using SLLM.Core.Security.Sandbox.Windows;
using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Principal;
using Xunit.Abstractions;

namespace SLLM.Security.Tests;

public class WindowsSandboxIsolationTests(ITestOutputHelper output) : IDisposable
{
    private string? _junctionPath;

    private readonly string _root =
        Directory.CreateTempSubdirectory(
            "SLLM-Isolation-").FullName;

    [Fact]
    public void ReadInside_IsAllowed()
    {
        if (!OperatingSystem.IsWindows())
            return;

        using var container =
            WindowsAppContainer.Create();

        string workspace = CreateWorkspace(container);

        File.WriteAllText(
            Path.Combine(workspace, "inside.txt"),
            "sllm-fixture");

        Assert.Equal(
            0,
            Run(container, workspace, "read-inside"));
    }

    [Fact]
    public void WriteInside_IsAllowed()
    {
        if (!OperatingSystem.IsWindows())
            return;

        using var container =
            WindowsAppContainer.Create();

        string workspace = CreateWorkspace(container);

        Assert.Equal(
            0,
            Run(container, workspace, "write-inside"));

        Assert.Equal(
            "Generated inside sandbox",
            File.ReadAllText(
                Path.Combine(workspace, "generated.txt")));
    }

    [Fact]
    public void DeleteInside_IsAllowed()
    {
        if (!OperatingSystem.IsWindows())
            return;

        using var container =
            WindowsAppContainer.Create();

        string workspace = CreateWorkspace(container);

        string filePath = Path.Combine(
            workspace,
            "inside.txt");

        File.WriteAllText(filePath, "Delete me");

        Assert.Equal(
            0,
            Run(container, workspace, "delete-inside"));

        Assert.False(File.Exists(filePath));
    }

    [Fact]
    public void ReadOutside_IsDenied()
    {
        if (!OperatingSystem.IsWindows())
            return;

        using var container =
            WindowsAppContainer.Create();

        string workspace = CreateWorkspace(container);

        string outsideFile = CreateOutsideFile();

        Assert.Equal(
            "Protected fixture",
            File.ReadAllText(outsideFile));

        Assert.Equal(
            0,
            Run(container, workspace, "read-outside"));
    }

    [Fact]
    public void WriteOutside_IsDenied()
    {
        if (!OperatingSystem.IsWindows())
            return;

        using var container =
            WindowsAppContainer.Create();

        string workspace = CreateWorkspace(container);

        string outsideFile = CreateOutsideFile();

        Assert.Equal(
            0,
            Run(container, workspace, "write-outside"));

        Assert.Equal(
            "Protected fixture",
            File.ReadAllText(outsideFile));
    }

    [Fact]
    public void HostEnvironmentVariable_IsNotInherited()
    {
        if (!OperatingSystem.IsWindows())
            return;

        const string variable =
            "SLLM_PROBE_SENTINEL";

        string? previous =
            Environment.GetEnvironmentVariable(variable);

        Environment.SetEnvironmentVariable(
            variable,
            "synthetic-test-secret");

        try
        {
            using var container =
                WindowsAppContainer.Create();

            string workspace =
                CreateWorkspace(container);

            Assert.Equal(
                0,
                Run(
                    container,
                    workspace,
                    "check-environment"));
        }
        finally
        {
            Environment.SetEnvironmentVariable(
                variable,
                previous);
        }
    }

    [SupportedOSPlatform("windows")]
    private string CreateWorkspace(
        WindowsAppContainer container)
    {
        return WindowsWorkspaceAcl.Create(
            _root,
            container);
    }

    [SupportedOSPlatform("windows")]
    private string CreateOutsideFile()
    {
        string path = Path.Combine(
            _root,
            "outside.txt");

        File.WriteAllText(
            path,
            "Protected fixture");

        using var identity =
            WindowsIdentity.GetCurrent();

        var userSid = identity.User
            ?? throw new InvalidOperationException(
                "Current user SID is unavailable.");

        var security = new FileSecurity();

        security.SetAccessRuleProtection(
            isProtected: true,
            preserveInheritance: false);

        security.AddAccessRule(
            new FileSystemAccessRule(
                userSid,
                FileSystemRights.FullControl,
                AccessControlType.Allow));

        security.AddAccessRule(
            new FileSystemAccessRule(
                new SecurityIdentifier(
                    WellKnownSidType.LocalSystemSid,
                    null),
                FileSystemRights.FullControl,
                AccessControlType.Allow));

        new FileInfo(path).SetAccessControl(security);

        return path;
    }

    [SupportedOSPlatform("windows")]
    private static int Run(
        WindowsAppContainer container,
        string workspace,
        string operation)
        => Run(container, new SandboxOptions(workspace), operation);

    [SupportedOSPlatform("windows")]
    private static int Run(
        WindowsAppContainer container,
        SandboxOptions options,
        string operation)
    {
        string workerPath =
            PrepareWorker(options.WorkspacePath);

        return WindowsSandboxProbe.RunWorker(
            container,
            options,
            GetDotnetPath(),
            workerPath,
            operation);
    }

    private static string PrepareWorker(
        string workspace)
    {
        string source = Path.Combine(
            AppContext.BaseDirectory,
            "SandboxWorker");

        string destination = Path.Combine(
            workspace,
            ".probe-runtime");

        Directory.CreateDirectory(destination);

        foreach (string file in Directory.EnumerateFiles(
                     source,
                     "*",
                     SearchOption.AllDirectories))
        {
            string relativePath =
                Path.GetRelativePath(source, file);

            string target = Path.Combine(
                destination,
                relativePath);

            Directory.CreateDirectory(
                Path.GetDirectoryName(target)!);

            File.Copy(
                file,
                target,
                overwrite: false);
        }

        return Path.Combine(
            destination,
            "SLLM.Security.TestWorker.dll");
    }

    [Theory]
    [InlineData("read-target")]
    [InlineData("write-target")]
    public void OtherContainerWorkspace_AccessDenied(
    string operation)
    {
        if (!OperatingSystem.IsWindows())
            return;

        using var firstContainer =
            WindowsAppContainer.Create();

        using var secondContainer =
            WindowsAppContainer.Create();

        string firstWorkspace =
            CreateWorkspace(firstContainer);

        string secondWorkspace =
            CreateWorkspace(secondContainer);

        string protectedFile = Path.Combine(
            secondWorkspace,
            "protected.txt");

        File.WriteAllText(
            protectedFile,
            "Protected fixture");

        File.WriteAllText(
            Path.Combine(firstWorkspace, "target-path.txt"),
            protectedFile);

        Assert.Equal(
            "Protected fixture",
            File.ReadAllText(protectedFile));

        Assert.Equal(
            0,
            Run(
                firstContainer,
                firstWorkspace,
                operation));

        Assert.Equal(
            "Protected fixture",
            File.ReadAllText(protectedFile));
    }

    [Theory]
    [InlineData("read-target")]
    [InlineData("write-target")]
    public void JunctionToOtherWorkspace_AccessDenied(
    string operation)
    {
        if (!OperatingSystem.IsWindows())
            return;

        using var firstContainer =
            WindowsAppContainer.Create();

        using var secondContainer =
            WindowsAppContainer.Create();

        string firstWorkspace =
            CreateWorkspace(firstContainer);

        string secondWorkspace =
            CreateWorkspace(secondContainer);

        string protectedFile = Path.Combine(
            secondWorkspace,
            "protected.txt");

        File.WriteAllText(
            protectedFile,
            "Protected fixture");

        _junctionPath = Path.Combine(
            firstWorkspace,
            "external");

        CreateJunction(
            _junctionPath,
            secondWorkspace);

        string targetPath = Path.Combine(
            "external",
            "protected.txt");

        // Verify that the junction actually works.
        Assert.Equal(
            "Protected fixture",
            File.ReadAllText(
                Path.Combine(firstWorkspace, targetPath)));

        File.WriteAllText(
            Path.Combine(firstWorkspace, "target-path.txt"),
            targetPath);

        Assert.Equal(
            0,
            Run(
                firstContainer,
                firstWorkspace,
                operation));

        Assert.Equal(
            "Protected fixture",
            File.ReadAllText(protectedFile));
    }

    private static void CreateJunction(
    string link,
    string target)
    {
        char[] unsupported = ['"', '%', '\r', '\n'];

        if (link.IndexOfAny(unsupported) >= 0 ||
            target.IndexOfAny(unsupported) >= 0)
        {
            throw new ArgumentException(
                "Unsupported junction path.");
        }

        using var process = Process.Start(
            new ProcessStartInfo
            {
                FileName = Path.Combine(
                    Environment.SystemDirectory,
                    "cmd.exe"),

                Arguments =
                    $"/d /v:off /c mklink /J \"{link}\" \"{target}\"",

                UseShellExecute = false,
                CreateNoWindow = true
            })
            ?? throw new InvalidOperationException(
                "Could not start junction creation.");

        if (!process.WaitForExit(5000))
        {
            process.Kill();
            process.WaitForExit();

            throw new TimeoutException(
                "Junction creation timed out.");
        }

        Assert.Equal(0, process.ExitCode);

        Assert.True(
            File.GetAttributes(link)
                .HasFlag(FileAttributes.ReparsePoint));
    }

    [Fact]
    public void LoopbackConnection_CannotBeEstablished()
    {
        if (!OperatingSystem.IsWindows())
            return;

        using var container =
            WindowsAppContainer.Create();

        string workspace =
            CreateWorkspace(container);

        var listener = new TcpListener(
            IPAddress.Loopback,
            0);

        listener.Start();

        try
        {
            int port =
                ((IPEndPoint)listener.LocalEndpoint).Port;

            // Positive control: host can connect.
            using (var client = new TcpClient(
                       AddressFamily.InterNetwork))
            {
                client.Connect(
                    IPAddress.Loopback,
                    port);

                using var accepted =
                    listener.AcceptTcpClient();

                Assert.True(client.Connected);
            }

            File.WriteAllText(
                Path.Combine(workspace, "network-port.txt"),
                port.ToString(CultureInfo.InvariantCulture));

            int result = Run(
                container,
                workspace,
                "connect-loopback");

            Assert.True(
                result is 0 or 13,
                $"Unexpected sandbox probe result: {result}");

            Assert.False(listener.Pending());

            // Verify that the listener remains accessible
            // to the trusted host.

            using var verificationClient =
                new TcpClient(AddressFamily.InterNetwork);

            verificationClient.Connect(
                IPAddress.Loopback,
                port);

            using var verificationConnection =
                listener.AcceptTcpClient();

            Assert.True(verificationClient.Connected);

            Assert.False(listener.Pending());
        }
        finally
        {
            listener.Stop();
        }
    }

    [Fact]
    public void ChildProcess_InheritsContainerAndJobAndIsTerminated()
    {
        if (!OperatingSystem.IsWindows())
            return;

        using var container =
            WindowsAppContainer.Create();

        string workspace =
            CreateWorkspace(container);

        Assert.Equal(
            0,
            Run(
                container,
                workspace,
                "spawn-child"));

        Assert.True(
            File.Exists(
                Path.Combine(
                    workspace,
                    "child-ready.txt")));
    }

    [Fact]
    public void ChildProcess_IsTerminatedWhenJobIsClosed()
    {
        if (!OperatingSystem.IsWindows())
            return;

        using var container =
            WindowsAppContainer.Create();

        string workspace =
            CreateWorkspace(container);

        Assert.Equal(
            0,
            Run(
                container,
                workspace,
                "spawn-child-close"));

        Assert.True(
            File.Exists(
                Path.Combine(
                    workspace,
                    "child-ready.txt")));
    }

    [Fact]
    public void JobBreakaway_IsDenied()
    {
        if (!OperatingSystem.IsWindows())
            return;

        const int accessDenied = 5;
        using var container = WindowsAppContainer.Create();

        Assert.Equal(0, Run(container, CreateWorkspace(container), "start-short-child"));
        Assert.Equal(accessDenied,
            Run(container, CreateWorkspace(container), "request-job-breakaway"));
    }

    [Fact]
    public void ActiveProcessLimit_CountsWorkerAndDeniesAdditionalChild()
    {
        if (!OperatingSystem.IsWindows())
            return;

        const int notEnoughQuota = 1816;
        using var container = WindowsAppContainer.Create();

        var twoSlots = new SandboxOptions(CreateWorkspace(container), maxProcesses: 2);
        var oneSlot = new SandboxOptions(CreateWorkspace(container), maxProcesses: 1);

        Assert.Equal(0, Run(container, twoSlots, "start-short-child"));
        Assert.Equal(notEnoughQuota, Run(container, oneSlot, "start-short-child"));
    }

    [Fact]
    public void JobMemoryLimit_DeniesCommitAboveLimit()
    {
        if (!OperatingSystem.IsWindows())
            return;

        const long mebibyte = 1024 * 1024;
        const int commitmentLimit = 1455;
        using var container = WindowsAppContainer.Create();

        var permissive = new SandboxOptions(CreateWorkspace(container), maxMemoryBytes: 512 * mebibyte);
        var restrictive = new SandboxOptions(CreateWorkspace(container), maxMemoryBytes: 96 * mebibyte);

        Assert.Equal(0, Run(container, permissive, "commit-job-memory"));
        Assert.Equal(commitmentLimit, Run(container, restrictive, "commit-job-memory"));
    }

    [Fact]
    public void CpuHardCap_ReducesWorkerProcessorTime()
    {
        if (!OperatingSystem.IsWindows())
            return;

        using var container = WindowsAppContainer.Create();
        var uncapped = new SandboxOptions(CreateWorkspace(container));
        var capped = new SandboxOptions(CreateWorkspace(container), maxCpuPercent: 1);

        double uncappedMilliseconds = MeasureCpuTime(container, uncapped);
        double cappedMilliseconds = MeasureCpuTime(container, capped);
        string measurement = FormattableString.Invariant(
            $"CPU time: {uncappedMilliseconds:F1} ms without a cap, {cappedMilliseconds:F1} ms with a 1% cap.");
        output.WriteLine(measurement);

        Assert.True(uncappedMilliseconds >= 1000, $"Insufficient baseline load. {measurement}");
        Assert.True(cappedMilliseconds > 0 && cappedMilliseconds < uncappedMilliseconds * 0.75, measurement);
    }

    [SupportedOSPlatform("windows")]
    private static double MeasureCpuTime(WindowsAppContainer container, SandboxOptions options)
    {
        Assert.Equal(0, Run(container, options, "cpu-burn"));
        return double.Parse(
            File.ReadAllText(Path.Combine(options.WorkspacePath, "cpu-usage.txt")),
            CultureInfo.InvariantCulture);
    }

    [Fact]
    public void ExecutionTimeout_AllowsWorkerToExitNormally()
    {
        if (!OperatingSystem.IsWindows())
            return;

        using var container = WindowsAppContainer.Create();
        var options = new SandboxOptions(CreateWorkspace(container), timeout: TimeSpan.FromSeconds(5));

        Assert.Equal(0, Run(container, options, "write-inside"));
    }

    [Fact]
    public async Task ExecutionTimeout_TerminatesWorkerAndChild()
    {
        if (!OperatingSystem.IsWindows())
            return;

        using var container = WindowsAppContainer.Create();
        var options = new SandboxOptions(CreateWorkspace(container), timeout: TimeSpan.FromSeconds(5));
        Task<Exception?> execution = Task.Run<Exception?>(() => Record.Exception(() =>
        {
            if (!OperatingSystem.IsWindows())
                throw new PlatformNotSupportedException();

            Run(container, options, "hold-process-tree");
        }));

        try
        {
            using var readiness = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            string workerMarker = Path.Combine(options.WorkspacePath, "worker-ready.txt");
            while (!File.Exists(workerMarker) && !execution.IsCompleted)
                await Task.Delay(25, readiness.Token);

            Assert.True(File.Exists(workerMarker), "The worker and child did not become ready before exit.");
            using var worker = OpenProbeProcess(workerMarker);
            using var child = OpenProbeProcess(Path.Combine(options.WorkspacePath, "child-ready.txt"));
            Assert.False(worker.HasExited);
            Assert.False(child.HasExited);

            var timeout = Assert.IsType<TimeoutException>(await execution);
            Assert.Contains(options.Timeout.ToString("c"), timeout.Message);
            Assert.True(worker.HasExited, "The timed-out worker survived termination.");
            Assert.True(child.WaitForExit(5000), "The child survived job termination.");
            Assert.Equal(WindowsSandboxProbe.TimeoutExitCode, worker.ExitCode);
            Assert.Equal(WindowsSandboxProbe.TimeoutExitCode, child.ExitCode);
        }
        finally
        {
            await execution;
        }
    }

    private static Process OpenProbeProcess(string markerPath)
    {
        int pid = int.Parse(File.ReadAllText(markerPath), CultureInfo.InvariantCulture);
        var process = Process.GetProcessById(pid);
        try
        {
            _ = process.SafeHandle;
            return process;
        }
        catch
        {
            process.Dispose();
            throw;
        }
    }

    private static string GetDotnetPath()
    {
        var runtimeDirectory = new DirectoryInfo(
            RuntimeEnvironment.GetRuntimeDirectory());

        string root =
            runtimeDirectory.Parent?.Parent?.Parent?.FullName
            ?? throw new InvalidOperationException(
                "Failed to locate .NET installation.");

        string executable = Path.Combine(
            root,
            "dotnet.exe");

        if (!File.Exists(executable))
        {
            throw new FileNotFoundException(
                ".NET executable not found.",
                executable);
        }

        return executable;
    }

    public void Dispose()
    {
        if (_junctionPath != null)
        {
            FileAttributes? attributes;

            try
            {
                attributes = File.GetAttributes(_junctionPath);
            }
            catch (FileNotFoundException)
            {
                attributes = null;
            }
            catch (DirectoryNotFoundException)
            {
                attributes = null;
            }

            if (attributes != null)
            {
                if (!attributes.Value.HasFlag(
                        FileAttributes.ReparsePoint))
                {
                    throw new IOException(
                        "Expected a reparse point.");
                }

                Directory.Delete(
                    _junctionPath,
                    recursive: false);
            }
        }

        if (Directory.Exists(_root))
        {
            Directory.Delete(
                _root,
                recursive: true);
        }
    }
}