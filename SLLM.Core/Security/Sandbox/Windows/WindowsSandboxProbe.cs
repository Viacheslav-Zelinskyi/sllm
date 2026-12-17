using Microsoft.Win32.SafeHandles;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Security.Principal;
using System.Text;

namespace SLLM.Core.Security.Sandbox.Windows;

[SupportedOSPlatform("windows")]
internal static class WindowsSandboxProbe
{
    internal static int Run(
        WindowsAppContainer container,
        string workspacePath)
    {
        using var job = WindowsJob.Create(
            new SandboxOptions(workspacePath));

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

            string executable = Path.Combine(
                Environment.SystemDirectory,
                "cmd.exe");

            var commandLine = new StringBuilder(
                $"\"{executable}\" /d /q /c exit 42");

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

            uint waitResult =
                WindowsProcessNative.WaitForSingleObject(
                    process,
                    10_000);

            if (waitResult ==
                WindowsProcessNative.WaitTimeout)
            {
                job.Terminate();

                throw new TimeoutException(
                    "Sandbox probe timed out.");
            }

            if (waitResult !=
                WindowsProcessNative.WaitObject0)
            {
                throw LastError();
            }

            if (!WindowsProcessNative.GetExitCodeProcess(
                    process,
                    out uint exitCode))
            {
                throw LastError();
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

    private static Win32Exception LastError()
    {
        return new Win32Exception(
            Marshal.GetLastWin32Error());
    }
}