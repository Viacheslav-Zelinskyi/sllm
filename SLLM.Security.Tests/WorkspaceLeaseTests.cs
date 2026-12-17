using SLLM.Core.Storage;
using SLLM.Core.Workspaces;
using Xunit;

namespace SLLM.Security.Tests;

public sealed class WorkspaceLeaseTests : IDisposable
{
    private readonly Guid _workspaceId = Guid.NewGuid();

    private readonly string _lockPath;

    public WorkspaceLeaseTests()
    {
        SllmPaths.Initialize();

        _lockPath = Path.Combine(
            SllmPaths.WorkspaceLeasesDirectory,
            $"{_workspaceId:D}.lock");
    }

    [Fact]
    public void Acquire_CreatesLease()
    {
        using var lease =
            WorkspaceLease.Acquire(_workspaceId);

        Assert.True(lease.IsHeld);

        Assert.Equal(
            _workspaceId,
            lease.WorkspaceId);

        Assert.True(File.Exists(_lockPath));
    }

    [Fact]
    public void SecondLease_IsDenied()
    {
        using var first =
            WorkspaceLease.Acquire(_workspaceId);

        Assert.ThrowsAny<IOException>(() =>
        {
            using var second =
                WorkspaceLease.Acquire(_workspaceId);
        });
    }

    [Fact]
    public void ReleasedLease_CanBeAcquiredAgain()
    {
        using (var first =
               WorkspaceLease.Acquire(_workspaceId))
        {
            Assert.True(first.IsHeld);
        }

        using var second =
            WorkspaceLease.Acquire(_workspaceId);

        Assert.True(second.IsHeld);
    }

    [Fact]
    public void Dispose_ReleasesLease()
    {
        using var lease =
            WorkspaceLease.Acquire(_workspaceId);

        lease.Dispose();

        Assert.False(lease.IsHeld);

        using var second =
            WorkspaceLease.Acquire(_workspaceId);

        Assert.True(second.IsHeld);
    }

    [Fact]
    public void DifferentWorkspaces_CanHoldIndependentLeases()
    {
        Guid secondId = Guid.NewGuid();

        string secondPath = Path.Combine(
            SllmPaths.WorkspaceLeasesDirectory,
            $"{secondId:D}.lock");

        try
        {
            using var first =
                WorkspaceLease.Acquire(_workspaceId);

            using var second =
                WorkspaceLease.Acquire(secondId);

            Assert.True(first.IsHeld);
            Assert.True(second.IsHeld);
        }
        finally
        {
            File.Delete(secondPath);
        }
    }

    [Fact]
    public void EmptyWorkspaceId_IsRejected()
    {
        Assert.Throws<ArgumentException>(() =>
        {
            using var lease =
                WorkspaceLease.Acquire(Guid.Empty);
        });
    }

    [Fact]
    public void DisposedLeaseFile_RemainsOnDisk()
    {
        using (var lease =
               WorkspaceLease.Acquire(_workspaceId))
        {
            Assert.True(lease.IsHeld);
        }

        Assert.True(File.Exists(_lockPath));
    }

    [Fact]
    public void AcquireExisting_MissingFile_IsRejected()
    {
        Assert.False(File.Exists(_lockPath));

        Assert.Throws<FileNotFoundException>(() =>
        {
            using var lease =
                WorkspaceLease.AcquireExisting(
                    _workspaceId);
        });

        Assert.False(File.Exists(_lockPath));
    }

    [Fact]
    public void AcquireExisting_ReleasedLease_IsAllowed()
    {
        using (var lease =
               WorkspaceLease.Acquire(_workspaceId))
        {
        }

        using var recoveredLease =
            WorkspaceLease.AcquireExisting(
                _workspaceId);

        Assert.True(recoveredLease.IsHeld);
    }

    public void Dispose()
    {
        // Unique test-owned file.
        // No other process should be using this ID.
        File.Delete(_lockPath);
    }
}