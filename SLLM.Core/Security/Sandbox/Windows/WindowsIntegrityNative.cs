using Microsoft.Win32.SafeHandles;
using System.Runtime.InteropServices;

namespace SLLM.Core.Security.Sandbox.Windows;

internal static class WindowsIntegrityNative
{
    internal const uint ReadControl = 0x00020000;

    internal const uint WriteOwner = 0x00080000;

    internal const uint FileShareAll = 0x00000007;

    internal const uint OpenExisting = 3;

    internal const uint FileFlagBackupSemantics =
        0x02000000;

    internal const uint FileFlagOpenReparsePoint =
        0x00200000;

    internal const uint LabelSecurityInformation =
        0x00000010;

    internal const uint SaclSecurityInformation =
        0x00000008;

    internal const uint SeFileObject = 1;

    internal const uint SddlRevision = 1;

    [DllImport(
        "kernel32.dll",
        EntryPoint = "CreateFileW",
        CharSet = CharSet.Unicode,
        ExactSpelling = true,
        SetLastError = true)]
    internal static extern SafeFileHandle CreateFile(
        string path,
        uint desiredAccess,
        uint shareMode,
        IntPtr securityAttributes,
        uint creationDisposition,
        uint flagsAndAttributes,
        IntPtr templateFile);

    [DllImport(
        "advapi32.dll",
        EntryPoint =
            "ConvertStringSecurityDescriptorToSecurityDescriptorW",
        CharSet = CharSet.Unicode,
        ExactSpelling = true,
        SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool ConvertStringSecurityDescriptor(
        string descriptor,
        uint revision,
        out IntPtr securityDescriptor,
        out uint descriptorSize);

    [DllImport(
        "advapi32.dll",
        SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool GetSecurityDescriptorSacl(
        IntPtr securityDescriptor,
        [MarshalAs(UnmanagedType.Bool)]
        out bool saclPresent,
        out IntPtr sacl,
        [MarshalAs(UnmanagedType.Bool)]
        out bool saclDefaulted);

    [DllImport("advapi32.dll")]
    internal static extern uint SetSecurityInfo(
        SafeFileHandle handle,
        uint objectType,
        uint securityInformation,
        IntPtr owner,
        IntPtr group,
        IntPtr dacl,
        IntPtr sacl);

    [DllImport("advapi32.dll")]
    internal static extern uint GetSecurityInfo(
        SafeFileHandle handle,
        uint objectType,
        uint securityInformation,
        out IntPtr owner,
        out IntPtr group,
        out IntPtr dacl,
        out IntPtr sacl,
        out IntPtr securityDescriptor);

    [DllImport(
        "advapi32.dll",
        EntryPoint =
            "ConvertSecurityDescriptorToStringSecurityDescriptorW",
        CharSet = CharSet.Unicode,
        ExactSpelling = true,
        SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool ConvertSecurityDescriptorToString(
        IntPtr securityDescriptor,
        uint revision,
        uint securityInformation,
        out IntPtr descriptor,
        out uint descriptorLength);

    [DllImport("kernel32.dll")]
    internal static extern IntPtr LocalFree(
        IntPtr memory);
}