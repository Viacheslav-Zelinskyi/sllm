namespace SLLM.Core.Security.FileSystem.Native;

[Flags]
internal enum NativeFileAccess : uint
{
    FileReadData       = 0x00000001,
    FileWriteData      = 0x00000002,
    FileAppendData     = 0x00000004,
    FileReadAttributes = 0x00000080,
    FileWriteAttributes = 0x00000100,
    Delete             = 0x00010000,
    Synchronize        = 0x00100000
}

[Flags]
internal enum NativeFileShare : uint
{
    None   = 0x00000000,
    Read   = 0x00000001,
    Write  = 0x00000002,
    Delete = 0x00000004
}

public enum NativeFileType : uint
{
    Disk = 0x0001
}

[Flags]
internal enum NativeFileAttributes : uint
{
    None = 0x00000000,
    ReadOnly = 0x00000001,
    Hidden = 0x00000002,
    System = 0x00000004,
    Directory = 0x00000010,
    Archive = 0x00000020,
    Normal = 0x00000080,
    ReparsePoint = 0x00000400
}

internal enum NtCreateDisposition : uint
{
    FileSupersede   = 0x00000000,
    FileOpen        = 0x00000001,
    FileCreate      = 0x00000002,
    FileOpenIf      = 0x00000003,
    FileOverwrite   = 0x00000004,
    FileOverwriteIf = 0x00000005
}

[Flags]
internal enum NtCreateOptions : uint
{
    FileDirectoryFile         = 0x00000001,
    FileSynchronousIoNonAlert = 0x00000020,
    FileNonDirectoryFile      = 0x00000040,
    FileOpenReparsePoint      = 0x00200000
}

public enum Win32CreationDisposition : uint
{
    OpenExisting = 3
}

[Flags]
public enum Win32FileFlagsAndAttributes : uint
{
    OpenReparsePoint = 0x00200000,
    BackupSemantics = 0x02000000
}