using Microsoft.Win32.SafeHandles;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace SLLM.Core.Security.Sandbox.Windows;

[SupportedOSPlatform("windows")]
internal sealed class WindowsJob : IDisposable
{
    private readonly SafeFileHandle _handle;

    private WindowsJob(SafeFileHandle handle)
    {
        _handle = handle;
    }

    internal SafeFileHandle Handle => _handle;

    public static WindowsJob Create(
        SandboxOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        var handle = WindowsJobNative.CreateJobObject(
            IntPtr.Zero,
            null);

        if (handle.IsInvalid)
        {
            int error = Marshal.GetLastWin32Error();

            handle.Dispose();

            throw new Win32Exception(error);
        }

        try
        {
            var information =
                new WindowsJobNative.ExtendedLimitInformation
                {
                    BasicLimitInformation =
                        new WindowsJobNative.BasicLimitInformation
                        {
                            LimitFlags =
                                WindowsJobNative
                                    .JobObjectLimitActiveProcess |
                                WindowsJobNative
                                    .JobObjectLimitJobMemory |
                                WindowsJobNative
                                    .JobObjectLimitKillOnJobClose,

                            ActiveProcessLimit =
                                checked((uint)options.MaxProcesses)
                        },

                    JobMemoryLimit =
                        checked((nuint)options.MaxMemoryBytes)
                };

            bool success =
                WindowsJobNative.SetInformationJobObject(
                    handle,
                    WindowsJobNative.JobObjectInformationClass
                        .ExtendedLimitInformation,
                    ref information,
                    (uint)Marshal.SizeOf<
                        WindowsJobNative.ExtendedLimitInformation>());

            if (!success)
            {
                throw new Win32Exception(
                    Marshal.GetLastWin32Error());
            }

            if (options.MaxCpuPercent is int cpuPercent)
                ConfigureCpuLimit(handle, cpuPercent);

            return new WindowsJob(handle);
        }
        catch
        {
            handle.Dispose();

            throw;
        }
    }

    private static void ConfigureCpuLimit(SafeFileHandle handle, int cpuPercent)
    {
        var information = new WindowsJobNative.CpuRateControlInformation
        {
            ControlFlags = WindowsJobNative.JobObjectCpuRateControlEnable |
                WindowsJobNative.JobObjectCpuRateControlHardCap,
            CpuRate = checked((uint)cpuPercent * 100u)
        };

        if (!WindowsJobNative.SetCpuRateControlInformation(
                handle,
                WindowsJobNative.JobObjectInformationClass.CpuRateControlInformation,
                ref information,
                (uint)Marshal.SizeOf<WindowsJobNative.CpuRateControlInformation>()))
        {
            int error = Marshal.GetLastWin32Error();
            throw new Win32Exception(error, $"Failed to set the job CPU hard cap to {cpuPercent}% (Win32 error {error}).");
        }
    }

    public void AssignProcess(
        SafeProcessHandle process)
    {
        ObjectDisposedException.ThrowIf(
            _handle.IsClosed,
            this);

        if (!WindowsJobNative.AssignProcessToJobObject(
                _handle,
                process))
        {
            throw new Win32Exception(
                Marshal.GetLastWin32Error());
        }
    }

    internal WindowsJobNative.ExtendedLimitInformation
        GetLimitInformation()
    {
        ObjectDisposedException.ThrowIf(
            _handle.IsClosed,
            this);

        bool success =
            WindowsJobNative.QueryInformationJobObject(
                _handle,
                WindowsJobNative.JobObjectInformationClass
                    .ExtendedLimitInformation,
                out var information,
                (uint)Marshal.SizeOf<
                    WindowsJobNative.ExtendedLimitInformation>(),
                out _);

        if (!success)
        {
            throw new Win32Exception(
                Marshal.GetLastWin32Error());
        }

        return information;
    }

    internal WindowsJobNative.CpuRateControlInformation GetCpuRateInformation()
    {
        ObjectDisposedException.ThrowIf(_handle.IsClosed, this);

        if (!WindowsJobNative.QueryCpuRateControlInformation(
                _handle,
                WindowsJobNative.JobObjectInformationClass.CpuRateControlInformation,
                out var information,
                (uint)Marshal.SizeOf<WindowsJobNative.CpuRateControlInformation>(),
                out _))
        {
            throw new Win32Exception(Marshal.GetLastWin32Error());
        }

        return information;
    }

    public void Terminate(uint exitCode = 1)
    {
        ObjectDisposedException.ThrowIf(
            _handle.IsClosed,
            this);

        if (!WindowsJobNative.TerminateJobObject(
                _handle,
                exitCode))
        {
            throw new Win32Exception(
                Marshal.GetLastWin32Error());
        }
    }

    public void Dispose()
    {
        _handle.Dispose();
    }
}