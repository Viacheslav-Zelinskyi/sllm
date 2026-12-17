using Microsoft.Win32.SafeHandles;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace SLLM.Core.Security.Sandbox.Windows;

[SupportedOSPlatform("windows")]
internal static class WindowsIntegrity
{
    private const string LowIntegrityDescriptor =
        "S:(ML;OICI;NW;;;LW)";

    internal static void SetLow(string trustedPath)
    {
        using var handle = Open(
            trustedPath,
            WindowsIntegrityNative.WriteOwner |
            WindowsIntegrityNative.ReadControl);

        if (!WindowsIntegrityNative
                .ConvertStringSecurityDescriptor(
                    LowIntegrityDescriptor,
                    WindowsIntegrityNative.SddlRevision,
                    out var descriptor,
                    out _))
        {
            throw new Win32Exception(
                Marshal.GetLastWin32Error());
        }

        try
        {
            if (!WindowsIntegrityNative
                    .GetSecurityDescriptorSacl(
                        descriptor,
                        out bool present,
                        out var sacl,
                        out _))
            {
                throw new Win32Exception(
                    Marshal.GetLastWin32Error());
            }

            if (!present || sacl == IntPtr.Zero)
            {
                throw new InvalidOperationException(
                    "Mandatory integrity label is missing.");
            }

            uint result =
                WindowsIntegrityNative.SetSecurityInfo(
                    handle,
                    WindowsIntegrityNative.SeFileObject,
                    WindowsIntegrityNative
                        .LabelSecurityInformation,
                    IntPtr.Zero,
                    IntPtr.Zero,
                    IntPtr.Zero,
                    sacl);

            if (result != 0)
            {
                throw new Win32Exception(
                    (int)result);
            }
        }
        finally
        {
            WindowsIntegrityNative.LocalFree(descriptor);
        }
    }

    internal static string GetLabel(string trustedPath)
    {
        using var handle = Open(
            trustedPath,
            WindowsIntegrityNative.ReadControl);

        uint result =
            WindowsIntegrityNative.GetSecurityInfo(
                handle,
                WindowsIntegrityNative.SeFileObject,
                WindowsIntegrityNative
                    .LabelSecurityInformation,
                out _,
                out _,
                out _,
                out _,
                out var descriptor);

        if (result != 0)
        {
            throw new Win32Exception(
                (int)result);
        }

        try
        {
            if (!WindowsIntegrityNative
                    .ConvertSecurityDescriptorToString(
                        descriptor,
                        WindowsIntegrityNative.SddlRevision,
                        WindowsIntegrityNative
                            .LabelSecurityInformation,
                        out var text,
                        out _))
            {
                throw new Win32Exception(
                    Marshal.GetLastWin32Error());
            }

            try
            {
                return Marshal.PtrToStringUni(text)
                    ?? throw new InvalidOperationException(
                        "Failed to read integrity label.");
            }
            finally
            {
                WindowsIntegrityNative.LocalFree(text);
            }
        }
        finally
        {
            WindowsIntegrityNative.LocalFree(descriptor);
        }
    }

    private static SafeFileHandle Open(
        string path,
        uint access)
    {
        var handle = WindowsIntegrityNative.CreateFile(
            path,
            access,
            WindowsIntegrityNative.FileShareAll,
            IntPtr.Zero,
            WindowsIntegrityNative.OpenExisting,
            WindowsIntegrityNative
                .FileFlagBackupSemantics |
            WindowsIntegrityNative
                .FileFlagOpenReparsePoint,
            IntPtr.Zero);

        if (handle.IsInvalid)
        {
            int error = Marshal.GetLastWin32Error();

            handle.Dispose();

            throw new Win32Exception(error);
        }

        return handle;
    }
}