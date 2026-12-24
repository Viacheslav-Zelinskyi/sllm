using Microsoft.Win32.SafeHandles;
using System.ComponentModel;
using System.Runtime.InteropServices;

namespace SLLM.Core.Security.FileSystem.Native;

internal static class WindowsFileNative
{
    public static SafeFileHandle OpenVolumeRoot(
        string path)
    {
        var handle = CreateFileW(
            path,
            NativeFileAccess.FileReadData | NativeFileAccess.FileReadAttributes,
            NativeFileShare.Read,
            IntPtr.Zero,
            Win32CreationDisposition.OpenExisting,
            Win32FileFlagsAndAttributes.BackupSemantics |
            Win32FileFlagsAndAttributes.OpenReparsePoint,
            IntPtr.Zero);

        if (handle.IsInvalid)
        {
            int error = Marshal.GetLastWin32Error();

            handle.Dispose();

            throw new IOException(
                "Failed to open volume root.",
                new Win32Exception(error));
        }

        return handle;
    }

    public static SafeFileHandle OpenRelative(
        SafeFileHandle parent,
        string segment)
    {
        ValidateSegment(segment);

        IntPtr nameBuffer = IntPtr.Zero;
        IntPtr unicodeStringBuffer = IntPtr.Zero;

        bool parentReferenced = false;

        try
        {
            parent.DangerousAddRef(
                ref parentReferenced);

            nameBuffer =
                Marshal.StringToHGlobalUni(segment);

            ushort byteLength = checked(
                (ushort)(segment.Length * sizeof(char)));

            var unicodeString = new UnicodeString
            {
                Length = byteLength,

                MaximumLength = checked(
                    (ushort)(byteLength + sizeof(char))),

                Buffer = nameBuffer
            };

            unicodeStringBuffer =
                Marshal.AllocHGlobal(
                    Marshal.SizeOf<UnicodeString>());

            Marshal.StructureToPtr(
                unicodeString,
                unicodeStringBuffer,
                false);

            var attributes = new ObjectAttributes
            {
                Length = (uint)Marshal.SizeOf<
                    ObjectAttributes>(),

                RootDirectory =
                    parent.DangerousGetHandle(),

                ObjectName = unicodeStringBuffer,

                Attributes = 0,

                SecurityDescriptor = IntPtr.Zero,

                SecurityQualityOfService = IntPtr.Zero
            };

            int status = NtCreateFile(
                out IntPtr rawHandle,
                NativeFileAccess.FileReadData |
                NativeFileAccess.FileReadAttributes |
                NativeFileAccess.Synchronize,
                ref attributes,
                out _,
                IntPtr.Zero,
                NativeFileAttributes.None,
                NativeFileShare.Read,
                NtCreateDisposition.FileOpen,
                NtCreateOptions.FileSynchronousIoNonAlert |
                NtCreateOptions.FileOpenReparsePoint,
                IntPtr.Zero,
                0);

            if (status < 0)
            {
                uint error =
                    RtlNtStatusToDosError(status);

                throw new IOException(
                    $"Failed to open '{segment}'. " +
                    $"NTSTATUS: 0x{status:X8}",
                    new Win32Exception(
                        unchecked((int)error)));
            }

            var handle = new SafeFileHandle(
                rawHandle,
                ownsHandle: true);

            if (handle.IsInvalid)
            {
                handle.Dispose();

                throw new IOException(
                    "Invalid file handle returned.");
            }

            return handle;
        }
        finally
        {
            if (unicodeStringBuffer != IntPtr.Zero)
            {
                Marshal.FreeHGlobal(
                    unicodeStringBuffer);
            }

            if (nameBuffer != IntPtr.Zero)
            {
                Marshal.FreeHGlobal(nameBuffer);
            }

            if (parentReferenced)
            {
                parent.DangerousRelease();
            }
        }
    }

    public static FileSystemEntryInfo InspectHandle(
        SafeFileHandle handle)
    {
        if (GetFileType(handle) != NativeFileType.Disk)
        {
            throw new UnauthorizedAccessException(
                "Only disk file objects are allowed.");
        }

        if (!GetFileInformationByHandle(
                handle, out var info))
        {
            throw new IOException(
                "Failed to inspect file handle.",
                new Win32Exception(
                    Marshal.GetLastWin32Error()));
        }

        var attributes =
            (FileAttributes)info.FileAttributes;

        bool isDirectory =
            (attributes & FileAttributes.Directory) != 0;

        bool isReparsePoint =
            (attributes & FileAttributes.ReparsePoint) != 0;

        return new FileSystemEntryInfo(
            IsDirectory: isDirectory,
            IsRegularFile: !isDirectory && !isReparsePoint,
            IsSymbolicLink: isReparsePoint,
            HardLinkCount: info.NumberOfLinks);
    }

    public static SafeFileHandle CreateFile(SafeFileHandle parent,
        string segment)
    {
        ValidateSegment(segment);

        bool parentReferenced = false;
        IntPtr nameBuffer = IntPtr.Zero;
        IntPtr unicodeStringBuffer = IntPtr.Zero;

        try
        {
            parent.DangerousAddRef(ref parentReferenced);

            nameBuffer = Marshal.StringToHGlobalUni(segment);
            ushort byteLength = checked(
                (ushort)(segment.Length * sizeof(char)));
            var unicodeString = new UnicodeString
            {
                Length = byteLength,
                MaximumLength = checked(
                    (ushort)(byteLength + sizeof(char))),
                Buffer = nameBuffer
            };

            unicodeStringBuffer = Marshal.AllocHGlobal(
                Marshal.SizeOf<UnicodeString>());

            Marshal.StructureToPtr(
                unicodeString,
                unicodeStringBuffer,
                false);

            var attributes = new ObjectAttributes
            {
                Length = (uint)Marshal.SizeOf<
                    ObjectAttributes>(),

                RootDirectory =
                    parent.DangerousGetHandle(),

                ObjectName = unicodeStringBuffer,

                Attributes = 0,

                SecurityDescriptor = IntPtr.Zero,

                SecurityQualityOfService = IntPtr.Zero
            };

            var status = NtCreateFile(
                out IntPtr rawHandle,
                NativeFileAccess.FileWriteData |
                NativeFileAccess.FileReadAttributes |
                NativeFileAccess.Synchronize,
                ref attributes,
                out _,
                IntPtr.Zero,
                NativeFileAttributes.Normal,
                NativeFileShare.None,
                NtCreateDisposition.FileCreate,
                NtCreateOptions.FileNonDirectoryFile |
                NtCreateOptions.FileSynchronousIoNonAlert |
                NtCreateOptions.FileOpenReparsePoint,
                IntPtr.Zero,
                0
            );

            if (status < 0)
            {
                uint error = RtlNtStatusToDosError(status);

                throw new IOException(
                    $"Failed to create '{segment}'. " +
                    $"NTSTATUS: 0x{status:X8}",
                    new Win32Exception(
                        unchecked((int)error)));
            }

            var handle = new SafeFileHandle(
                rawHandle,
                ownsHandle: true);

            if (handle.IsInvalid)
            {
                handle.Dispose();

                throw new IOException(
                    "Invalid file handle returned.");
            }

            return handle;
        }
        finally
        {
            if (unicodeStringBuffer != IntPtr.Zero)
            {
                Marshal.FreeHGlobal(unicodeStringBuffer);
            }

            if (nameBuffer != IntPtr.Zero)
            {
                Marshal.FreeHGlobal(nameBuffer);
            }

            if (parentReferenced)
            {
                parent.DangerousRelease();
            }
        }
    }

    private static void ValidateSegment(string segment)
    {
        if (string.IsNullOrEmpty(segment) ||
            segment.Length >
            SecureFileSystemLimits.MaxSegmentLength ||
            segment is "." or ".." ||
            segment.EndsWith('.') ||
            segment.EndsWith(' ') ||
            segment.IndexOfAny(
                Path.GetInvalidFileNameChars()) >= 0 ||
            segment.Any(char.IsControl))
        {
            throw new UnauthorizedAccessException(
                "Invalid relative path component.");
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct UnicodeString
    {
        public ushort Length;
        public ushort MaximumLength;
        public IntPtr Buffer;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct ObjectAttributes
    {
        public uint Length;
        public IntPtr RootDirectory;
        public IntPtr ObjectName;
        public uint Attributes;
        public IntPtr SecurityDescriptor;
        public IntPtr SecurityQualityOfService;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct IoStatusBlock
    {
        public IntPtr Status;
        public UIntPtr Information;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct ByHandleFileInformation
    {
        public uint FileAttributes;

        public uint CreationTimeLow;
        public uint CreationTimeHigh;

        public uint LastAccessTimeLow;
        public uint LastAccessTimeHigh;

        public uint LastWriteTimeLow;
        public uint LastWriteTimeHigh;

        public uint VolumeSerialNumber;

        public uint FileSizeHigh;
        public uint FileSizeLow;

        public uint NumberOfLinks;

        public uint FileIndexHigh;
        public uint FileIndexLow;
    }

    [DllImport("ntdll.dll", ExactSpelling = true)]
    private static extern int NtCreateFile(
        out IntPtr fileHandle,
        NativeFileAccess desiredAccess,
        ref ObjectAttributes objectAttributes,
        out IoStatusBlock ioStatusBlock,
        IntPtr allocationSize,
        NativeFileAttributes fileAttributes,
        NativeFileShare shareAccess,
        NtCreateDisposition createDisposition,
        NtCreateOptions createOptions,
        IntPtr eaBuffer,
        uint eaLength);

    [DllImport("ntdll.dll", ExactSpelling = true)]
    private static extern uint RtlNtStatusToDosError(
        int status);

    [DllImport(
        "kernel32.dll",
        CharSet = CharSet.Unicode,
        SetLastError = true,
        ExactSpelling = true)]
    private static extern SafeFileHandle CreateFileW(
        string fileName,
        NativeFileAccess desiredAccess,
        NativeFileShare shareMode,
        IntPtr securityAttributes,
        Win32CreationDisposition creationDisposition,
        Win32FileFlagsAndAttributes flagsAndAttributes,
        IntPtr templateFile);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern NativeFileType GetFileType(
        SafeFileHandle handle);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetFileInformationByHandle(
        SafeFileHandle handle,
        out ByHandleFileInformation information);
}