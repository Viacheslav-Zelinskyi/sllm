using Microsoft.Win32.SafeHandles;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Text;
using SLLM.Core.Security.Sandbox.Windows;

namespace SLLM.Security.TestWorker;

[SupportedOSPlatform("windows")]
internal static class JobLimitProbe
{
    private const uint CreateBreakawayFromJob = 0x01000000;
    private const uint MemCommit = 0x1000;
    private const uint MemReserve = 0x2000;
    private const uint MemRelease = 0x8000;
    private const uint PageReadWrite = 0x04;
    private const nuint CommitBytes = 128 * 1024 * 1024;

    internal static int StartShortChild() => StartChild(0);

    internal static int RequestBreakaway() => StartChild(CreateBreakawayFromJob);

    internal static int CommitMemory()
    {
        IntPtr address = VirtualAlloc(
            IntPtr.Zero, CommitBytes, MemReserve | MemCommit, PageReadWrite);

        if (address == IntPtr.Zero)
            return Marshal.GetLastWin32Error();

        if (!VirtualFree(address, 0, MemRelease))
            throw new Win32Exception(Marshal.GetLastWin32Error());

        return 0;
    }

    private static int StartChild(uint flags)
    {
        string executable = Environment.ProcessPath
            ?? throw new InvalidOperationException("Process executable is unavailable.");
        string assemblyPath = typeof(JobLimitProbe).Assembly.Location;
        var commandLine = new StringBuilder(
            $"\"{executable}\" \"{assemblyPath}\" sandbox-probe check-environment");
        var startup = new WindowsProcessNative.StartupInfoEx
        {
            StartupInfo = new WindowsProcessNative.StartupInfo
            {
                Size = (uint)Marshal.SizeOf<WindowsProcessNative.StartupInfo>()
            }
        };

        if (!WindowsProcessNative.CreateProcess(
                executable,
                commandLine,
                IntPtr.Zero,
                IntPtr.Zero,
                false,
                flags | WindowsProcessNative.CreateNoWindow,
                IntPtr.Zero,
                Environment.CurrentDirectory,
                ref startup,
                out var information))
        {
            return Marshal.GetLastWin32Error();
        }

        using var child = new SafeProcessHandle(information.Process, ownsHandle: true);
        using var thread = new SafeWaitHandle(information.Thread, ownsHandle: true);

        uint wait = WindowsProcessNative.WaitForSingleObject(child, 5000);
        if (wait == WindowsProcessNative.WaitTimeout)
            throw new TimeoutException("Short-lived child did not exit.");
        if (wait != WindowsProcessNative.WaitObject0 ||
            !WindowsProcessNative.GetExitCodeProcess(child, out uint exitCode))
        {
            throw new Win32Exception(Marshal.GetLastWin32Error());
        }

        if (exitCode != 0)
            throw new InvalidOperationException($"Short-lived child exited: {exitCode}.");

        return 0;
    }

    [DllImport("kernel32.dll", ExactSpelling = true, SetLastError = true)]
    private static extern IntPtr VirtualAlloc(
        IntPtr address, nuint size, uint allocationType, uint protection);

    [DllImport("kernel32.dll", ExactSpelling = true, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool VirtualFree(IntPtr address, nuint size, uint freeType);
}