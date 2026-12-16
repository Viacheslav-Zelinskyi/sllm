namespace SLLM.Core.Security.FileSystem;

public sealed record FileSystemEntryInfo(
    bool IsDirectory,
    bool IsRegularFile,
    bool IsSymbolicLink,
    uint HardLinkCount);