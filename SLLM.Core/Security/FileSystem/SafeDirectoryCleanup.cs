using SLLM.Core.Storage;

namespace SLLM.Core.Security.FileSystem;

internal static class SafeDirectoryCleanup
{
    public static void DeleteTemporaryWorkspace(Guid id)
    {
        if (id == Guid.Empty)
        {
            throw new ArgumentException(
                "Invalid workspace ID.",
                nameof(id));
        }

        if (!OperatingSystem.IsWindows() &&
            !OperatingSystem.IsLinux())
        {
            throw new PlatformNotSupportedException();
        }

        string temporaryRoot = Path.GetFullPath(
            SllmPaths.TemporaryWorkspacesDirectory);

        string workspacePath = Path.Combine(
            temporaryRoot,
            id.ToString("D"));

        EnsureSafeRoot(workspacePath);

        DeleteDirectory(workspacePath);
    }

    private static void EnsureSafeRoot(string path)
    {
        string? current = path;

        while (current != null)
        {
            var attributes = File.GetAttributes(current);

            if ((attributes &
                 FileAttributes.ReparsePoint) != 0)
            {
                throw new UnauthorizedAccessException(
                    $"Reparse point in cleanup root: {current}");
            }

            if ((attributes &
                 FileAttributes.Directory) == 0)
            {
                throw new IOException(
                    $"Expected directory: {current}");
            }

            current = Path.GetDirectoryName(current);
        }
    }

    private static void DeleteDirectory(string path)
    {
        var attributes = File.GetAttributes(path);

        if ((attributes &
             FileAttributes.ReparsePoint) != 0)
        {
            throw new UnauthorizedAccessException(
                $"Cleanup directory was replaced: {path}");
        }

        if ((attributes &
             FileAttributes.Directory) == 0)
        {
            throw new IOException(
                $"Expected directory: {path}");
        }

        foreach (string entry in
                 Directory.EnumerateFileSystemEntries(path))
        {
            DeleteEntry(entry);
        }

        Directory.Delete(path, recursive: false);
    }

    private static void DeleteEntry(string path)
    {
        var attributes = File.GetAttributes(path);

        bool isReparsePoint =
            (attributes &
             FileAttributes.ReparsePoint) != 0;

        bool isDirectory =
            (attributes &
             FileAttributes.Directory) != 0;

        if (isReparsePoint)
        {
            DeleteLink(path, isDirectory);
            return;
        }

        if (isDirectory)
        {
            DeleteDirectory(path);
            return;
        }

        DeleteFile(path);
    }

    private static void DeleteLink(
        string path,
        bool isDirectory)
    {
        if (OperatingSystem.IsWindows() &&
            isDirectory)
        {
            Directory.Delete(path, recursive: false);
        }
        else
        {
            File.Delete(path);
        }
    }

    private static void DeleteFile(string path)
    {
        IFileSystemInspector inspector =
            OperatingSystem.IsWindows()
                ? new WindowsFileSystemInspector()
                : new LinuxFileSystemInspector();

        var entry = inspector.Inspect(path);

        if (entry == null ||
            !entry.IsRegularFile ||
            entry.IsSymbolicLink ||
            entry.HardLinkCount == 0)
        {
            throw new IOException(
                $"Unsupported filesystem entry: {path}");
        }

        File.Delete(path);
    }
}