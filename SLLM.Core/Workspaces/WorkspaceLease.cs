using SLLM.Core.Storage;

namespace SLLM.Core.Workspaces;

internal sealed class WorkspaceLease : IDisposable
{
    private FileStream? _stream;

    public Guid WorkspaceId { get; }

    public string LockPath { get; }

    public bool IsHeld => _stream != null;

    private WorkspaceLease(
        Guid workspaceId,
        string lockPath,
        FileStream stream)
    {
        WorkspaceId = workspaceId;
        LockPath = lockPath;
        _stream = stream;
    }

    public static WorkspaceLease Acquire(Guid workspaceId)
    {
        return AcquireInternal(
            workspaceId,
            FileMode.OpenOrCreate);
    }

    public static WorkspaceLease AcquireExisting(
        Guid workspaceId)
    {
        return AcquireInternal(
            workspaceId,
            FileMode.Open);
    }

    private static WorkspaceLease AcquireInternal(
        Guid workspaceId,
        FileMode mode)
    {
        if (workspaceId == Guid.Empty)
        {
            throw new ArgumentException(
                "Invalid workspace ID.",
                nameof(workspaceId));
        }

        if (!OperatingSystem.IsWindows() &&
            !OperatingSystem.IsLinux())
        {
            throw new PlatformNotSupportedException();
        }

        string lockPath = GetLockPath(workspaceId);

        ValidateLockPath(lockPath);

        var stream = new FileStream(
            lockPath,
            mode,
            FileAccess.ReadWrite,
            FileShare.None);

        try
        {
            ValidateLockPath(lockPath);

            return new WorkspaceLease(
                workspaceId,
                lockPath,
                stream);
        }
        catch
        {
            stream.Dispose();
            throw;
        }
    }

    private static string GetLockPath(Guid workspaceId)
    {
        return Path.GetFullPath(
            Path.Combine(
                SllmPaths.WorkspaceLeasesDirectory,
                $"{workspaceId:D}.lock"));
    }

    private static void ValidateLockPath(string path)
    {
        string? current = path;

        while (current != null)
        {
            try
            {
                var attributes =
                    File.GetAttributes(current);

                if ((attributes &
                     FileAttributes.ReparsePoint) != 0)
                {
                    throw new UnauthorizedAccessException(
                        $"Reparse point in lease path: {current}");
                }

                bool isDirectory =
                    (attributes &
                     FileAttributes.Directory) != 0;

                bool isLockFile =
                    string.Equals(
                        current,
                        path,
                        StringComparison.Ordinal);

                if (isLockFile && isDirectory)
                {
                    throw new IOException(
                        $"Expected lease file: {current}");
                }

                if (!isLockFile && !isDirectory)
                {
                    throw new IOException(
                        $"Expected directory: {current}");
                }
            }
            catch (FileNotFoundException)
                when (string.Equals(
                    current,
                    path,
                    StringComparison.Ordinal))
            {
                // The lock file may not exist yet.
            }

            current = Path.GetDirectoryName(current);
        }
    }

    public void Dispose()
    {
        Interlocked.Exchange(
            ref _stream,
            null)?.Dispose();
    }
}