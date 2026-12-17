using SLLM.Core.Security.FileSystem;
using SLLM.Core.Storage;
using SLLM.Core.Workspaces;
using SLLM.Core.Workspaces.Models;
using SLLM.Security.Tests.Helpers;
using Xunit;
using static SLLM.Security.Tests.Helpers.FileSystemTestHelper;

namespace SLLM.Security.Tests;

public sealed class TemporaryWorkspaceRecoveryTests
    : IDisposable
{
    private readonly Guid _id = Guid.NewGuid();

    private readonly string _workspacePath;
    private readonly string _leasePath;

    private readonly TemporaryWorkspaceRecovery _recovery;

    public TemporaryWorkspaceRecoveryTests()
    {
        SllmPaths.Initialize();

        IFileSystemInspector inspector =
            OperatingSystem.IsWindows()
                ? new WindowsFileSystemInspector()
                : OperatingSystem.IsLinux()
                    ? new LinuxFileSystemInspector()
                    : throw new PlatformNotSupportedException();

        _recovery =
            new TemporaryWorkspaceRecovery(inspector);

        _workspacePath = Path.Combine(
            SllmPaths.TemporaryWorkspacesDirectory,
            _id.ToString("D"));

        _leasePath = Path.Combine(
            SllmPaths.WorkspaceLeasesDirectory,
            $"{_id:D}.lock");

        Directory.CreateDirectory(_workspacePath);
    }

    private WorkspaceRecoveryEntry GetEntry()
    {
        return Assert.Single(
            _recovery.Scan(),
            entry => entry.WorkspaceId == _id);
    }

    [Fact]
    public void MissingLease_IsDetected()
    {
        var entry = GetEntry();

        Assert.Equal(
            WorkspaceRecoveryStatus.MissingLease,
            entry.Status);

        Assert.False(File.Exists(_leasePath));

        Assert.True(
            Directory.Exists(_workspacePath));
    }

    [Fact]
    public void ReleasedLease_IsRecoveryCandidate()
    {
        using (var lease =
               WorkspaceLease.Acquire(_id))
        {
            Assert.True(lease.IsHeld);
        }

        var entry = GetEntry();

        Assert.Equal(
            WorkspaceRecoveryStatus.Candidate,
            entry.Status);

        Assert.True(
            Directory.Exists(_workspacePath));
    }

    [Fact]
    public void ActiveLease_IsNotRecoveryCandidate()
    {
        using var lease =
            WorkspaceLease.Acquire(_id);

        var entry = GetEntry();

        Assert.Equal(
            WorkspaceRecoveryStatus.LeaseUnavailable,
            entry.Status);

        Assert.True(lease.IsHeld);
    }

    [Fact]
    public void Scan_DoesNotDeleteWorkspaceFiles()
    {
        string filePath = Path.Combine(
            _workspacePath,
            "important.txt");

        File.WriteAllText(
            filePath,
            "Recovery test data");

        using (var lease =
               WorkspaceLease.Acquire(_id))
        {
        }

        var entry = GetEntry();

        Assert.Equal(
            WorkspaceRecoveryStatus.Candidate,
            entry.Status);

        Assert.True(File.Exists(filePath));

        Assert.Equal(
            "Recovery test data",
            File.ReadAllText(filePath));
    }

    [Fact]
    public void Scan_ReleasesInspectionLease()
    {
        using (var lease =
               WorkspaceLease.Acquire(_id))
        {
        }

        Assert.Equal(
            WorkspaceRecoveryStatus.Candidate,
            GetEntry().Status);

        using var recoveredLease =
            WorkspaceLease.AcquireExisting(_id);

        Assert.True(recoveredLease.IsHeld);
    }

    [Fact]
    public void InvalidDirectoryName_IsDetected()
    {
        string invalidPath = Path.Combine(
            SllmPaths.TemporaryWorkspacesDirectory,
            $"invalid-{Guid.NewGuid():N}");

        Directory.CreateDirectory(invalidPath);

        try
        {
            var entry = Assert.Single(
                _recovery.Scan(),
                item => item.RootPath == invalidPath);

            Assert.Equal(
                WorkspaceRecoveryStatus.InvalidDirectoryName,
                entry.Status);

            Assert.Null(entry.WorkspaceId);

            Assert.True(
                Directory.Exists(invalidPath));
        }
        finally
        {
            Directory.Delete(
                invalidPath,
                recursive: false);
        }
    }

    [Fact]
    public async Task ActiveWorker_IsNotRecoveryCandidate()
    {
        await using var worker =
            await LeaseTestWorker.StartAsync(_id);

        var entry = GetEntry();

        Assert.Equal(
            WorkspaceRecoveryStatus.LeaseUnavailable,
            entry.Status);
    }

    [Fact]
    public async Task CrashedWorker_IsRecoveryCandidate()
    {
        await using var worker =
            await LeaseTestWorker.StartAsync(_id);

        Assert.Equal(
            WorkspaceRecoveryStatus.LeaseUnavailable,
            GetEntry().Status);

        await worker.KillAsync();

        Assert.Equal(
            WorkspaceRecoveryStatus.Candidate,
            GetEntry().Status);

        Assert.True(
            Directory.Exists(_workspacePath));
    }

    [Fact]
    public void SymbolicLinkWorkspace_IsRejected()
    {
        string target = Path.Combine(
            SllmPaths.TemporaryWorkspacesDirectory,
            $"target-{Guid.NewGuid():N}");

        Directory.CreateDirectory(target);

        try
        {
            using (var lease = WorkspaceLease.Acquire(_id))
            {
            }

            Directory.Delete(_workspacePath);

            Directory.CreateSymbolicLink(
                _workspacePath, target);

            Assert.Equal(
                WorkspaceRecoveryStatus.UnsafePath,
                GetEntry().Status);

            Assert.True(Directory.Exists(target));
        }
        finally
        {
            if (new DirectoryInfo(_workspacePath).LinkTarget != null)
            {
                if (OperatingSystem.IsWindows())
                    Directory.Delete(_workspacePath, false);
                else
                    File.Delete(_workspacePath);
            }

            Directory.CreateDirectory(_workspacePath);

            Directory.Delete(target, false);
        }
    }

    [Fact]
    public void JunctionWorkspace_IsRejected()
    {
        if (!OperatingSystem.IsWindows())
            return;

        string target = Path.Combine(
            SllmPaths.TemporaryWorkspacesDirectory,
            $"junction-target-{Guid.NewGuid():N}");

        Directory.CreateDirectory(target);

        try
        {
            using (var lease = WorkspaceLease.Acquire(_id))
            {
            }

            Directory.Delete(_workspacePath);

            CreateJunction(_workspacePath, target);

            Assert.Equal(
                WorkspaceRecoveryStatus.UnsafePath,
                GetEntry().Status);

            Assert.True(Directory.Exists(target));
        }
        finally
        {
            if (Directory.Exists(_workspacePath))
            {
                Directory.Delete(
                    _workspacePath,
                    recursive: false);
            }

            Directory.CreateDirectory(_workspacePath);

            Directory.Delete(target, false);
        }
    }

    [Fact]
    public void SymbolicLinkLease_IsRejected()
    {
        string target = Path.Combine(
            _workspacePath,
            "external-lock.txt");

        File.WriteAllText(target, "Test data");

        File.CreateSymbolicLink(
            _leasePath, target);

        Assert.Equal(
            WorkspaceRecoveryStatus.UnsafePath,
            GetEntry().Status);

        Assert.Equal(
            "Test data",
            File.ReadAllText(target));
    }

    [Fact]
    public void HardLinkedLease_IsRejected()
    {
        string target = Path.Combine(
            _workspacePath,
            "external-lock.txt");

        File.WriteAllText(target, "Test data");

        CreateHardLink(_leasePath, target);

        Assert.Equal(
            WorkspaceRecoveryStatus.UnsafePath,
            GetEntry().Status);

        Assert.Equal(
            "Test data",
            File.ReadAllText(target));
    }

    [Fact]
    public void DirectoryInsteadOfLease_IsRejected()
    {
        Directory.CreateDirectory(_leasePath);

        try
        {
            Assert.Equal(
                WorkspaceRecoveryStatus.UnsafePath,
                GetEntry().Status);

            Assert.True(
                Directory.Exists(_leasePath));
        }
        finally
        {
            Directory.Delete(
                _leasePath,
                recursive: false);
        }
    }

    [Fact]
    public void RegularFileInsteadOfWorkspace_IsRejected()
    {
        Directory.Delete(_workspacePath);

        try
        {
            File.WriteAllText(
                _workspacePath,
                "Not a workspace");

            using (var lease = WorkspaceLease.Acquire(_id))
            {
            }

            Assert.Equal(
                WorkspaceRecoveryStatus.UnsafePath,
                GetEntry().Status);

            Assert.Equal(
                "Not a workspace",
                File.ReadAllText(_workspacePath));
        }
        finally
        {
            File.Delete(_workspacePath);

            Directory.CreateDirectory(_workspacePath);
        }
    }

    public void Dispose()
    {
        if (Directory.Exists(_workspacePath))
        {
            // Only controlled, test-owned files.
            Directory.Delete(
                _workspacePath,
                recursive: true);
        }

        File.Delete(_leasePath);
    }
}