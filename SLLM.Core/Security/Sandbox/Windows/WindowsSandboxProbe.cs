using Microsoft.Win32.SafeHandles;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Security.Principal;
using System.Text;

namespace SLLM.Core.Security.Sandbox.Windows;

[SupportedOSPlatform("windows")]
internal static class WindowsSandboxProbe
{
    internal const int TimeoutExitCode = 1460;
    private const uint TerminationWaitMilliseconds = 5000;
    private const uint MaxFiniteWaitMilliseconds = uint.MaxValue - 1;

    private enum ChildCleanupMode
    {
        None,
        Terminate,
        CloseJob
    }

    internal static int Run(
        WindowsAppContainer container,
        string workspacePath)
    {
        string executable = Path.Combine(
            Environment.SystemDirectory,
            "cmd.exe");

        return RunCore(
            container,
            new SandboxOptions(workspacePath),
            executable,
            new StringBuilder(
                $"\"{executable}\" /d /q /c exit 42"));
    }

    internal static int RunWorker(
        WindowsAppContainer container,
        SandboxOptions options,
        string dotnetPath,
        string workerPath,
        string operation)
    {
        if (operation is not (
            "read-inside" or
            "write-inside" or
            "delete-inside" or
            "read-outside" or
            "write-outside" or
            "check-environment" or
            "read-target" or
            "write-target" or
            "connect-loopback" or
            "spawn-child" or
            "spawn-child-close" or
            "hold-process-tree" or
            "start-short-child" or
            "request-job-breakaway" or
            "commit-job-memory" or
            "cpu-burn"))
        {
            throw new ArgumentException(
                "Unsupported probe operation.",
                nameof(operation));
        }

        if (!Path.IsPathFullyQualified(dotnetPath) ||
            !Path.IsPathFullyQualified(workerPath) ||
            dotnetPath.Contains('"') ||
            workerPath.Contains('"'))
        {
            throw new ArgumentException(
                "Invalid test executable path.");
        }

        string workerOperation = operation == "spawn-child-close"
            ? "spawn-child"
            : operation;

        var commandLine = new StringBuilder(
            $"\"{dotnetPath}\" " +
            $"\"{workerPath}\" " +
            $"sandbox-probe {workerOperation}");

        var cleanupMode = operation switch
        {
            "spawn-child" => ChildCleanupMode.Terminate,
            "spawn-child-close" => ChildCleanupMode.CloseJob,
            _ => ChildCleanupMode.None
        };

        return RunCore(
            container,
            options,
            dotnetPath,
            commandLine,
            cleanupMode);
    }

    private static int RunCore(
        WindowsAppContainer container,
        SandboxOptions options,
        string executable,
        StringBuilder commandLine,
        ChildCleanupMode cleanupMode = ChildCleanupMode.None)
    {
        using var job = WindowsJob.Create(options);
        string workspacePath = options.WorkspacePath;

        var sidHandle = container.SidHandle;

        bool sidReference = false;

        IntPtr attributes = IntPtr.Zero;
        IntPtr capabilities = IntPtr.Zero;
        IntPtr jobs = IntPtr.Zero;
        IntPtr environment = IntPtr.Zero;

        bool attributesInitialized = false;

        try
        {
            sidHandle.DangerousAddRef(
                ref sidReference);

            nuint size = 0;

            WindowsProcessNative
                .InitializeProcThreadAttributeList(
                    IntPtr.Zero,
                    2,
                    0,
                    ref size);

            if (size == 0 ||
                Marshal.GetLastWin32Error() !=
                WindowsProcessNative.ErrorInsufficientBuffer)
            {
                throw LastError();
            }

            attributes = Marshal.AllocHGlobal(
                checked((nint)size));

            if (!WindowsProcessNative
                    .InitializeProcThreadAttributeList(
                        attributes,
                        2,
                        0,
                        ref size))
            {
                throw LastError();
            }

            attributesInitialized = true;

            // AppContainer security capabilities.

            var security =
                new WindowsAppContainerNative
                    .SecurityCapabilities
                {
                    AppContainerSid =
                        sidHandle.DangerousGetHandle(),

                    Capabilities = IntPtr.Zero,

                    CapabilityCount = 0,

                    Reserved = 0
                };

            int securitySize = Marshal.SizeOf<
                WindowsAppContainerNative
                    .SecurityCapabilities>();

            capabilities =
                Marshal.AllocHGlobal(securitySize);

            Marshal.StructureToPtr(
                security,
                capabilities,
                false);

            AddAttribute(
                attributes,
                WindowsProcessNative
                    .SecurityCapabilitiesAttribute,
                capabilities,
                (nuint)securitySize);

            // Job Object assignment.

            jobs = Marshal.AllocHGlobal(IntPtr.Size);

            Marshal.WriteIntPtr(
                jobs,
                job.Handle.DangerousGetHandle());

            AddAttribute(
                attributes,
                WindowsProcessNative.JobListAttribute,
                jobs,
                (nuint)IntPtr.Size);

            // Clean environment.

            string windowsDirectory =
                Environment.GetFolderPath(
                    Environment.SpecialFolder.Windows);

            string localAppData =
                Environment.GetFolderPath(
                    Environment.SpecialFolder.LocalApplicationData);

            if (string.IsNullOrWhiteSpace(windowsDirectory) ||
                string.IsNullOrWhiteSpace(localAppData))
            {
                throw new InvalidOperationException(
                    "Required Windows directories are unavailable.");
            }

            environment = Marshal.StringToHGlobalUni(
                $"LOCALAPPDATA={localAppData}\0" +
                $"SystemRoot={windowsDirectory}\0\0");

            var startup =
                new WindowsProcessNative.StartupInfoEx
                {
                    StartupInfo =
                        new WindowsProcessNative.StartupInfo
                        {
                            Size = (uint)Marshal.SizeOf<
                                WindowsProcessNative
                                    .StartupInfoEx>()
                        },

                    AttributeList = attributes
                };

            uint flags =
                WindowsProcessNative.CreateSuspended |
                WindowsProcessNative
                    .ExtendedStartupInfoPresent |
                WindowsProcessNative
                    .CreateUnicodeEnvironment |
                WindowsProcessNative.CreateNoWindow;

            bool created =
                WindowsProcessNative.CreateProcess(
                    executable,
                    commandLine,
                    IntPtr.Zero,
                    IntPtr.Zero,
                    false,
                    flags,
                    environment,
                    workspacePath,
                    ref startup,
                    out var information);

            if (!created)
            {
                throw LastError();
            }

            using var process = new SafeProcessHandle(
                information.Process,
                ownsHandle: true);

            using var thread = new SafeWaitHandle(
                information.Thread,
                ownsHandle: true);

            // No application code has been resumed yet.

            VerifyJob(process, job);

            VerifyAppContainer(
                process,
                container.Sid);

            long executionStart = Stopwatch.GetTimestamp();
            uint previousSuspendCount =
                WindowsProcessNative.ResumeThread(thread);

            if (previousSuspendCount == uint.MaxValue)
            {
                throw LastError();
            }

            if (previousSuspendCount != 1)
            {
                throw new InvalidOperationException(
                    "Unexpected thread suspend count.");
            }

            if (!WaitForExit(process, executionStart, options.Timeout))
            {
                TerminateTimedOutJob(job, process);
                throw new TimeoutException(
                    $"Sandbox probe exceeded its execution timeout ({options.Timeout:c}).");
            }

            if (!WindowsProcessNative.GetExitCodeProcess(
                    process,
                    out uint exitCode))
            {
                throw LastError();
            }

            if (cleanupMode != ChildCleanupMode.None && exitCode == 0)
            {
                VerifyAndTerminateChild(
                    container,
                    workspacePath,
                    job,
                    cleanupMode);
            }

            return unchecked((int)exitCode);
        }
        finally
        {
            if (attributesInitialized)
            {
                WindowsProcessNative
                    .DeleteProcThreadAttributeList(
                        attributes);
            }

            Marshal.FreeHGlobal(attributes);
            Marshal.FreeHGlobal(capabilities);
            Marshal.FreeHGlobal(jobs);
            Marshal.FreeHGlobal(environment);

            if (sidReference)
            {
                sidHandle.DangerousRelease();
            }
        }
    }

    private static bool WaitForExit(
        SafeProcessHandle process,
        long executionStart,
        TimeSpan timeout)
    {
        while (true)
        {
            TimeSpan remaining = timeout - Stopwatch.GetElapsedTime(executionStart);
            uint waitMilliseconds = (uint)Math.Clamp(
                Math.Ceiling(remaining.TotalMilliseconds), 0, MaxFiniteWaitMilliseconds);
            uint result = WindowsProcessNative.WaitForSingleObject(process, waitMilliseconds);

            if (result == WindowsProcessNative.WaitObject0)
                return true;
            if (result != WindowsProcessNative.WaitTimeout)
                throw LastError();
            if (Stopwatch.GetElapsedTime(executionStart) >= timeout)
                return false;
        }
    }

    private static void TerminateTimedOutJob(WindowsJob job, SafeProcessHandle process)
    {
        job.Terminate(TimeoutExitCode);
        uint result = WindowsProcessNative.WaitForSingleObject(process, TerminationWaitMilliseconds);

        if (result == WindowsProcessNative.WaitTimeout)
            throw new InvalidOperationException("Timed-out sandbox worker did not exit after job termination.");
        if (result != WindowsProcessNative.WaitObject0)
            throw LastError();
    }

    private static void AddAttribute(
        IntPtr attributes,
        nuint attribute,
        IntPtr value,
        nuint size)
    {
        if (!WindowsProcessNative.UpdateProcThreadAttribute(
                attributes,
                0,
                attribute,
                value,
                size,
                IntPtr.Zero,
                IntPtr.Zero))
        {
            throw LastError();
        }
    }

    private static void VerifyJob(
        SafeProcessHandle process,
        WindowsJob job)
    {
        if (!WindowsProcessNative.IsProcessInJob(
                process,
                job.Handle,
                out bool assigned))
        {
            throw LastError();
        }

        if (!assigned)
        {
            throw new InvalidOperationException(
                "Process is not assigned to its sandbox job.");
        }
    }

    private static void VerifyAppContainer(
        SafeProcessHandle process,
        string expectedSid)
    {
        if (!WindowsProcessNative.OpenProcessToken(
                process,
                WindowsProcessNative.TokenQuery,
                out var token))
        {
            throw LastError();
        }

        using (token)
        {
            WindowsProcessNative.GetTokenInformation(
                token,
                WindowsProcessNative.TokenAppContainerSid,
                IntPtr.Zero,
                0,
                out uint size);

            if (size == 0 ||
                Marshal.GetLastWin32Error() !=
                WindowsProcessNative.ErrorInsufficientBuffer)
            {
                throw LastError();
            }

            IntPtr buffer = Marshal.AllocHGlobal(
                checked((int)size));

            try
            {
                if (!WindowsProcessNative.GetTokenInformation(
                        token,
                        WindowsProcessNative
                            .TokenAppContainerSid,
                        buffer,
                        size,
                        out _))
                {
                    throw LastError();
                }

                IntPtr sidPointer =
                    Marshal.ReadIntPtr(buffer);

                if (sidPointer == IntPtr.Zero)
                {
                    throw new InvalidOperationException(
                        "Process has no AppContainer SID.");
                }

                string actualSid =
                    new SecurityIdentifier(
                        sidPointer).Value;

                if (!string.Equals(
                        expectedSid,
                        actualSid,
                        StringComparison.Ordinal))
                {
                    throw new InvalidOperationException(
                        "Unexpected AppContainer SID.");
                }
            }
            finally
            {
                Marshal.FreeHGlobal(buffer);
            }
        }
    }

    private static void VerifyAndTerminateChild(
        WindowsAppContainer container,
        string workspacePath,
        WindowsJob job,
        ChildCleanupMode cleanupMode)
    {
        string markerPath = Path.Combine(
            workspacePath,
            "child-ready.txt");

        string content = File.ReadAllText(markerPath);

        if (!uint.TryParse(
                content,
                NumberStyles.None,
                CultureInfo.InvariantCulture,
                out uint processId) ||
            processId == 0)
        {
            throw new InvalidOperationException(
                "Invalid child process identifier.");
        }

        using var child =
            WindowsProcessNative.OpenProcess(
                WindowsProcessNative
                    .ProcessQueryLimitedInformation |
                WindowsProcessNative.Synchronize,
                false,
                processId);

        if (child.IsInvalid)
        {
            throw LastError();
        }

        // Verify that the child is assigned to the
        // exact same job, not merely any job.

        VerifyJob(child, job);

        // Verify the exact AppContainer identity.

        VerifyAppContainer(
            child,
            container.Sid);

        uint state =
            WindowsProcessNative.WaitForSingleObject(
                child,
                0);

        if (state == WindowsProcessNative.WaitObject0)
        {
            throw new InvalidOperationException(
                "Child process is not running.");
        }

        if (state != WindowsProcessNative.WaitTimeout)
        {
            throw LastError();
        }

        const uint terminationCode = 77;
        const uint naturalExitCode = 20;

        switch (cleanupMode)
        {
            case ChildCleanupMode.Terminate:
                job.Terminate(terminationCode);
                break;

            case ChildCleanupMode.CloseJob:
                // Exercise kill-on-close without explicit termination.
                job.Dispose();
                break;

            default:
                throw new ArgumentOutOfRangeException(
                    nameof(cleanupMode));
        }

        uint waitResult =
            WindowsProcessNative.WaitForSingleObject(
                child,
                5000);

        if (waitResult ==
            WindowsProcessNative.WaitTimeout)
        {
            throw new TimeoutException(
                $"Child process survived {cleanupMode}.");
        }

        if (waitResult !=
            WindowsProcessNative.WaitObject0)
        {
            throw LastError();
        }

        if (!WindowsProcessNative.GetExitCodeProcess(
                child,
                out uint exitCode))
        {
            throw LastError();
        }

        if (cleanupMode == ChildCleanupMode.Terminate &&
            exitCode != terminationCode)
        {
            throw new InvalidOperationException(
                $"Unexpected child exit code: {exitCode}");
        }

        if (cleanupMode == ChildCleanupMode.CloseJob &&
            exitCode == naturalExitCode)
        {
            throw new InvalidOperationException(
                "Child exited naturally instead of being terminated by job closure.");
        }
    }

    private static Win32Exception LastError()
    {
        return new Win32Exception(
            Marshal.GetLastWin32Error());
    }
}