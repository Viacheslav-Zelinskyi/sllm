using Microsoft.Win32.SafeHandles;
using System.Runtime.InteropServices;

namespace SLLM.Core.Security.Sandbox.Windows;

internal static class WindowsJobNative
{
    internal const uint JobObjectLimitActiveProcess =
        0x00000008;

    internal const uint JobObjectLimitJobMemory =
        0x00000200;

    internal const uint JobObjectLimitKillOnJobClose =
        0x00002000;

    internal const uint JobObjectCpuRateControlEnable = 0x00000001;

    internal const uint JobObjectCpuRateControlHardCap = 0x00000004;

    internal enum JobObjectInformationClass
    {
        ExtendedLimitInformation = 9,
        CpuRateControlInformation = 15
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct CpuRateControlInformation
    {
        public uint ControlFlags;
        public uint CpuRate;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct BasicLimitInformation
    {
        public long PerProcessUserTimeLimit;

        public long PerJobUserTimeLimit;

        public uint LimitFlags;

        public nuint MinimumWorkingSetSize;

        public nuint MaximumWorkingSetSize;

        public uint ActiveProcessLimit;

        public nuint Affinity;

        public uint PriorityClass;

        public uint SchedulingClass;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct IoCounters
    {
        public ulong ReadOperationCount;

        public ulong WriteOperationCount;

        public ulong OtherOperationCount;

        public ulong ReadTransferCount;

        public ulong WriteTransferCount;

        public ulong OtherTransferCount;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct ExtendedLimitInformation
    {
        public BasicLimitInformation BasicLimitInformation;

        public IoCounters IoInfo;

        public nuint ProcessMemoryLimit;

        public nuint JobMemoryLimit;

        public nuint PeakProcessMemoryUsed;

        public nuint PeakJobMemoryUsed;
    }

    [DllImport(
        "kernel32.dll",
        EntryPoint = "CreateJobObjectW",
        CharSet = CharSet.Unicode,
        ExactSpelling = true,
        SetLastError = true)]
    internal static extern SafeFileHandle CreateJobObject(
        IntPtr jobAttributes,
        string? name);

    [DllImport(
        "kernel32.dll",
        SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool SetInformationJobObject(
        SafeFileHandle job,
        JobObjectInformationClass informationClass,
        ref ExtendedLimitInformation information,
        uint informationLength);

    [DllImport(
        "kernel32.dll",
        SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool QueryInformationJobObject(
        SafeFileHandle job,
        JobObjectInformationClass informationClass,
        out ExtendedLimitInformation information,
        uint informationLength,
        out uint returnLength);

    [DllImport(
        "kernel32.dll",
        EntryPoint = "SetInformationJobObject",
        ExactSpelling = true,
        SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool SetCpuRateControlInformation(
        SafeFileHandle job,
        JobObjectInformationClass informationClass,
        ref CpuRateControlInformation information,
        uint informationLength);

    [DllImport(
        "kernel32.dll",
        EntryPoint = "QueryInformationJobObject",
        ExactSpelling = true,
        SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool QueryCpuRateControlInformation(
        SafeFileHandle job,
        JobObjectInformationClass informationClass,
        out CpuRateControlInformation information,
        uint informationLength,
        out uint returnLength);

    [DllImport(
        "kernel32.dll",
        SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool AssignProcessToJobObject(
        SafeFileHandle job,
        SafeProcessHandle process);

    [DllImport(
        "kernel32.dll",
        SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool TerminateJobObject(
        SafeFileHandle job,
        uint exitCode);
}