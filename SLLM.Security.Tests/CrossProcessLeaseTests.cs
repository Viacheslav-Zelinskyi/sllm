using SLLM.Core.Storage;
using SLLM.Core.Workspaces;
using SLLM.Security.Tests.Helpers;
using Xunit;

namespace SLLM.Security.Tests;

public sealed class CrossProcessLeaseTests : IDisposable
{
    private readonly Guid _workspaceId = Guid.NewGuid();

    private readonly string _lockPath;

    public CrossProcessLeaseTests()
    {
        SllmPaths.Initialize();

        _lockPath = Path.Combine(
            SllmPaths.WorkspaceLeasesDirectory,
            $"{_workspaceId:D}.lock");
    }

    [Fact]
    public async Task ActiveWorker_PreventsLeaseAcquisition()
    {
        await using var worker =
            await LeaseTestWorker.StartAsync(
                _workspaceId);

        Assert.ThrowsAny<IOException>(() =>
        {
            using var lease =
                WorkspaceLease.Acquire(_workspaceId);
        });
    }

    [Fact]
    public async Task GracefulWorkerExit_ReleasesLease()
    {
        await using var worker =
            await LeaseTestWorker.StartAsync(
                _workspaceId);

        Assert.ThrowsAny<IOException>(() =>
        {
            using var lease =
                WorkspaceLease.Acquire(_workspaceId);
        });

        await worker.ReleaseAsync();

        using var releasedLease =
            WorkspaceLease.Acquire(_workspaceId);

        Assert.True(releasedLease.IsHeld);
    }

    [Fact]
    public async Task ForcedWorkerExit_ReleasesLease()
    {
        await using var worker =
            await LeaseTestWorker.StartAsync(
                _workspaceId);

        Assert.ThrowsAny<IOException>(() =>
        {
            using var lease =
                WorkspaceLease.Acquire(_workspaceId);
        });

        await worker.KillAsync();

        using var recoveredLease =
            WorkspaceLease.Acquire(_workspaceId);

        Assert.True(recoveredLease.IsHeld);
    }

    [Fact]
    public async Task SecondWorker_CannotAcquireActiveLease()
    {
        await using var firstWorker =
            await LeaseTestWorker.StartAsync(
                _workspaceId);

        await Assert.ThrowsAnyAsync<IOException>(
            async () =>
            {
                await using var secondWorker =
                    await LeaseTestWorker.StartAsync(
                        _workspaceId);
            });

        // The original worker must still hold its lease.

        Assert.ThrowsAny<IOException>(() =>
        {
            using var lease =
                WorkspaceLease.Acquire(_workspaceId);
        });
    }

    public void Dispose()
    {
        // Unique test-owned lock file.
        // All workers must have exited before cleanup.
        File.Delete(_lockPath);
    }
}