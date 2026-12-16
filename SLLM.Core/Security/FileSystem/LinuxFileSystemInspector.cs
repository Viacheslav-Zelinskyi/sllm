using System.ComponentModel;
using System.Runtime.InteropServices;

namespace SLLM.Core.Security.FileSystem;

public sealed class LinuxFileSystemInspector
    : IFileSystemInspector
{
    private const int AtFdcwd = -100;

    private const int AtSymlinkNoFollow = 0x100;

    private const uint StatxType = 0x00000001;
    private const uint StatxNlink = 0x00000004;

    private const ushort FileTypeMask = 0xF000;

    private const ushort FileTypeRegular = 0x8000;
    private const ushort FileTypeDirectory = 0x4000;
    private const ushort FileTypeSymbolicLink = 0xA000;

    private const int Enoent = 2;

    public FileSystemEntryInfo? Inspect(string path)
    {
        if (!OperatingSystem.IsLinux())
        {
            throw new PlatformNotSupportedException();
        }

        ArgumentException.ThrowIfNullOrWhiteSpace(path);

        int result = Statx(
            AtFdcwd,
            path,
            AtSymlinkNoFollow,
            StatxType | StatxNlink,
            out var information);

        if (result != 0)
        {
            int error = Marshal.GetLastPInvokeError();

            if (error == Enoent)
            {
                return null;
            }

            throw new IOException(
                $"statx failed for '{path}', errno: {error}",
                new Win32Exception(error));
        }

        const uint requiredMask =
            StatxType | StatxNlink;

        if ((information.Mask & requiredMask) !=
            requiredMask)
        {
            throw new IOException(
                $"Required filesystem metadata " +
                $"is unavailable: {path}");
        }

        int fileType =
            information.Mode & FileTypeMask;

        return new FileSystemEntryInfo(
            IsDirectory:
                fileType == FileTypeDirectory,

            IsRegularFile:
                fileType == FileTypeRegular,

            IsSymbolicLink:
                fileType == FileTypeSymbolicLink,

            HardLinkCount:
                information.NumberOfLinks);
    }

    // Linux statx UAPI structure.
    // Reserve the complete native 256-byte buffer,
    // but expose only the fields we currently need.

    [StructLayout(
        LayoutKind.Explicit,
        Size = 256)]
    private struct StatxBuffer
    {
        [FieldOffset(0)]
        public uint Mask;

        [FieldOffset(16)]
        public uint NumberOfLinks;

        [FieldOffset(28)]
        public ushort Mode;
    }

    [DllImport(
        "libc",
        EntryPoint = "statx",
        SetLastError = true)]
    private static extern int Statx(
        int directoryFileDescriptor,
        [MarshalAs(UnmanagedType.LPUTF8Str)]
        string path,
        int flags,
        uint mask,
        out StatxBuffer buffer);
}