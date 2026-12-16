namespace SLLM.Core.Security.FileSystem;

public interface IFileSystemInspector
{
    FileSystemEntryInfo? Inspect(string path);
}