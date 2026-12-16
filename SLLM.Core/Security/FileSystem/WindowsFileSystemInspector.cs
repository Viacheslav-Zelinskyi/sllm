using Microsoft.Win32.SafeHandles;
using System.ComponentModel;
using System.Runtime.InteropServices;

namespace SLLM.Core.Security.FileSystem;

public sealed class WindowsFileSystemInspector
    : IFileSystemInspector
{
    private const uint FileReadAttributes = 0x0080;

    private const uint FileShareRead = 0x00000001;
    private const uint FileShareWrite = 0x00000002;
    private const uint FileShareDelete = 0x00000004;

    private const uint OpenExisting = 3;

    private const uint FileFlagBackupSemantics =
        0x02000000;

    private const uint FileFlagOpenReparsePoint =
        0x00200000;

    private const uint FileAttributeDirectory =
        0x00000010;

    private const uint FileAttributeReparsePoint =
        0x00000400;

    private const uint FileTypeDisk = 0x0001;

    private const int ErrorFileNotFound = 2;
    private const int ErrorPathNotFound = 3;

    public FileSystemEntryInfo? Inspect(string path)
    {
        if (!OperatingSystem.IsWindows())
        {
            throw new PlatformNotSupportedException();
        }

        ArgumentException.ThrowIfNullOrWhiteSpace(path);

        using SafeFileHandle handle = CreateFileW(
            path,
            FileReadAttributes,
            FileShareRead |
            FileShareWrite |
            FileShareDelete,
            IntPtr.Zero,
            OpenExisting,
            FileFlagBackupSemantics |
            FileFlagOpenReparsePoint,
            IntPtr.Zero);

        if (handle.IsInvalid)
        {
            int error = Marshal.GetLastPInvokeError();

            if (error is ErrorFileNotFound
                or ErrorPathNotFound)
            {
                return null;
            }

            throw CreateException(
                "CreateFileW", path, error);
        }

        if (GetFileType(handle) != FileTypeDisk)
        {
            throw new IOException(
                $"Unsupported filesystem object: {path}");
        }

        if (!GetFileInformationByHandle(
                handle, out var information))
        {
            int error = Marshal.GetLastPInvokeError();

            throw CreateException(
                "GetFileInformationByHandle",
                path,
                error);
        }

        bool isDirectory =
            (information.FileAttributes &
             FileAttributeDirectory) != 0;

        bool isReparsePoint =
            (information.FileAttributes &
             FileAttributeReparsePoint) != 0;

        return new FileSystemEntryInfo(
            IsDirectory: isDirectory,
            IsRegularFile: !isDirectory &&
                           !isReparsePoint,
            IsSymbolicLink: isReparsePoint,
            HardLinkCount: information.NumberOfLinks);
    }

    private static IOException CreateException(
        string operation,
        string path,
        int error)
    {
        var innerException = new Win32Exception(error);

        return new IOException(
            $"{operation} failed for '{path}': " +
            innerException.Message,
            innerException);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeFileTime
    {
        public uint LowDateTime;
        public uint HighDateTime;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct ByHandleFileInformation
    {
        public uint FileAttributes;

        public NativeFileTime CreationTime;
        public NativeFileTime LastAccessTime;
        public NativeFileTime LastWriteTime;

        public uint VolumeSerialNumber;

        public uint FileSizeHigh;
        public uint FileSizeLow;

        public uint NumberOfLinks;

        public uint FileIndexHigh;
        public uint FileIndexLow;
    }

    [DllImport(
        "kernel32.dll",
        EntryPoint = "CreateFileW",
        CharSet = CharSet.Unicode,
        ExactSpelling = true,
        SetLastError = true)]
    private static extern SafeFileHandle CreateFileW(
        string fileName,
        uint desiredAccess,
        uint shareMode,
        IntPtr securityAttributes,
        uint creationDisposition,
        uint flagsAndAttributes,
        IntPtr templateFile);

    [DllImport(
        "kernel32.dll",
        SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetFileInformationByHandle(
        SafeFileHandle file,
        out ByHandleFileInformation information);

    [DllImport(
        "kernel32.dll",
        SetLastError = true)]
    private static extern uint GetFileType(
        SafeFileHandle file);
}