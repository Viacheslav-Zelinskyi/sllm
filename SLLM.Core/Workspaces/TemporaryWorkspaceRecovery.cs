using SLLM.Core.Security.FileSystem;
using SLLM.Core.Storage;
using SLLM.Core.Workspaces.Models;

namespace SLLM.Core.Workspaces;

public sealed class TemporaryWorkspaceRecovery
{
    private readonly IFileSystemInspector _inspector;

    public TemporaryWorkspaceRecovery(
        IFileSystemInspector inspector)
    {
        _inspector = inspector;
    }

    public IReadOnlyList<WorkspaceRecoveryEntry> Scan()
    {
        string root = Path.GetFullPath(
            SllmPaths.TemporaryWorkspacesDirectory);

        EnsureDirectoryPath(root);

        var entries = new List<WorkspaceRecoveryEntry>();

        foreach (string path in
                 Directory.EnumerateFileSystemEntries(root))
        {
            entries.Add(Inspect(path));
        }

        return entries.ToArray();
    }

    private WorkspaceRecoveryEntry Inspect(string path)
    {
        string name = Path.GetFileName(path);

        if (!Guid.TryParseExact(
                name, "D", out Guid id) ||
            id == Guid.Empty)
        {
            return new WorkspaceRecoveryEntry(
                null,
                path,
                WorkspaceRecoveryStatus.InvalidDirectoryName,
                "Invalid workspace directory name.");
        }

        try
        {
            EnsureDirectoryPath(path);

            string leasePath = Path.Combine(
                SllmPaths.WorkspaceLeasesDirectory,
                $"{id:D}.lock");

            EnsureDirectoryPath(
                SllmPaths.WorkspaceLeasesDirectory);

            var leaseInfo =
                _inspector.Inspect(leasePath);

            if (leaseInfo == null)
            {
                return new WorkspaceRecoveryEntry(
                    id,
                    path,
                    WorkspaceRecoveryStatus.MissingLease,
                    "Workspace lease file does not exist.");
            }

            if (!leaseInfo.IsRegularFile ||
                leaseInfo.IsSymbolicLink ||
                leaseInfo.HardLinkCount != 1)
            {
                return new WorkspaceRecoveryEntry(
                    id,
                    path,
                    WorkspaceRecoveryStatus.UnsafePath,
                    "Invalid lease file.");
            }

            return InspectLease(id, path);
        }
        catch (UnauthorizedAccessException exception)
        {
            return new WorkspaceRecoveryEntry(
                id,
                path,
                WorkspaceRecoveryStatus.UnsafePath,
                exception.Message);
        }
        catch (Exception exception)
            when (exception is IOException
                or ArgumentException
                or NotSupportedException
                or DllNotFoundException
                or EntryPointNotFoundException)
        {
            return new WorkspaceRecoveryEntry(
                id,
                path,
                WorkspaceRecoveryStatus.InspectionFailed,
                exception.Message);
        }
    }

    private static WorkspaceRecoveryEntry InspectLease(
        Guid id,
        string path)
    {
        try
        {
            using var lease =
                WorkspaceLease.AcquireExisting(id);

            EnsureDirectoryPath(path);

            return new WorkspaceRecoveryEntry(
                id,
                path,
                WorkspaceRecoveryStatus.Candidate,
                "Lease is available. Cleanup requires " +
                "additional lifecycle verification.");
        }
        catch (FileNotFoundException exception)
        {
            return new WorkspaceRecoveryEntry(
                id,
                path,
                WorkspaceRecoveryStatus.MissingLease,
                exception.Message);
        }
        catch (IOException exception)
        {
            return new WorkspaceRecoveryEntry(
                id,
                path,
                WorkspaceRecoveryStatus.LeaseUnavailable,
                exception.Message);
        }
    }

    private static void EnsureDirectoryPath(string path)
    {
        string? current = Path.GetFullPath(path);

        while (current != null)
        {
            var attributes =
                File.GetAttributes(current);

            if ((attributes &
                 FileAttributes.ReparsePoint) != 0)
            {
                throw new UnauthorizedAccessException(
                    $"Reparse point detected: {current}");
            }

            if ((attributes &
                 FileAttributes.Directory) == 0)
            {
                throw new UnauthorizedAccessException(
                    $"Expected directory: {current}");
            }

            current = Path.GetDirectoryName(current);
        }
    }
}