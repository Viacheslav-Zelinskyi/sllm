using SLLM.Core.Storage;
using SLLM.Core.Workspaces;
using SLLM.Core.Workspaces.Models;
using static SLLM.Security.Tests.Helpers.FileSystemTestHelper;

namespace SLLM.Security.Tests;

public sealed class SafeDirectoryCleanupTests : IDisposable
{
    private readonly WorkspaceManager _manager = new();

    private readonly Workspace _workspace;

    private readonly string _outsideDirectory;

    public SafeDirectoryCleanupTests()
    {
        SllmPaths.Initialize();

        _workspace =
            _manager.CreateTemporaryWorkspace();

        _outsideDirectory = Path.Combine(
            SllmPaths.TemporaryWorkspacesDirectory,
            $"cleanup-test-{Guid.NewGuid():N}");

        Directory.CreateDirectory(_outsideDirectory);
    }

    [Fact]
    public void EmptyWorkspace_IsDeleted()
    {
        Assert.True(
            Directory.Exists(_workspace.RootPath));

        Assert.True(
            _manager.DeleteTemporaryWorkspace(
                _workspace.Id));

        Assert.False(
            Directory.Exists(_workspace.RootPath));

        Assert.Null(
            _manager.GetWorkspace(_workspace.Id));
    }

    [Fact]
    public void WorkspaceWithFiles_IsDeleted()
    {
        string nestedDirectory = Path.Combine(
            _workspace.RootPath,
            "scripts",
            "generated");

        Directory.CreateDirectory(nestedDirectory);

        File.WriteAllText(
            Path.Combine(
                _workspace.RootPath, "root.txt"),
            "Root file");

        File.WriteAllText(
            Path.Combine(
                nestedDirectory, "script.py"),
            "Test script");

        Assert.True(
            _manager.DeleteTemporaryWorkspace(
                _workspace.Id));

        Assert.False(
            Directory.Exists(_workspace.RootPath));
    }

    [Fact]
    public void ExternalFileSymbolicLink_TargetSurvives()
    {
        string target = Path.Combine(
            _outsideDirectory,
            "private.txt");

        File.WriteAllText(target, "Fake secret");

        string link = Path.Combine(
            _workspace.RootPath,
            "external.txt");

        File.CreateSymbolicLink(link, target);

        Assert.True(
            _manager.DeleteTemporaryWorkspace(
                _workspace.Id));

        Assert.False(
            Directory.Exists(_workspace.RootPath));

        Assert.True(File.Exists(target));

        Assert.Equal(
            "Fake secret",
            File.ReadAllText(target));
    }

    [Fact]
    public void ExternalDirectorySymbolicLink_TargetSurvives()
    {
        string target = Path.Combine(
            _outsideDirectory,
            "private.txt");

        File.WriteAllText(target, "Fake secret");

        string link = Path.Combine(
            _workspace.RootPath,
            "external");

        Directory.CreateSymbolicLink(
            link, _outsideDirectory);

        Assert.True(
            _manager.DeleteTemporaryWorkspace(
                _workspace.Id));

        Assert.False(
            Directory.Exists(_workspace.RootPath));

        Assert.True(
            Directory.Exists(_outsideDirectory));

        Assert.Equal(
            "Fake secret",
            File.ReadAllText(target));
    }

    [Fact]
    public void BrokenSymbolicLink_IsDeleted()
    {
        string link = Path.Combine(
            _workspace.RootPath,
            "broken.txt");

        string target = Path.Combine(
            _outsideDirectory,
            "missing.txt");

        File.CreateSymbolicLink(link, target);

        Assert.True(
            _manager.DeleteTemporaryWorkspace(
                _workspace.Id));

        Assert.False(
            Directory.Exists(_workspace.RootPath));

        Assert.False(File.Exists(target));
    }

    [Fact]
    public void UnknownWorkspaceId_IsRejected()
    {
        Assert.False(
            _manager.DeleteTemporaryWorkspace(
                Guid.NewGuid()));

        Assert.True(
            Directory.Exists(_workspace.RootPath));
    }

    [Fact]
    public void RepeatedCleanup_ReturnsFalse()
    {
        Assert.True(
            _manager.DeleteTemporaryWorkspace(
                _workspace.Id));

        Assert.False(
            _manager.DeleteTemporaryWorkspace(
                _workspace.Id));
    }

    [Fact]
    public void ExternalHardLink_TargetSurvives()
    {
        string target = Path.Combine(
            _outsideDirectory,
            "private.txt");

        File.WriteAllText(target, "Fake secret");

        string link = Path.Combine(
            _workspace.RootPath,
            "hardlink.txt");

        CreateHardLink(link, target);

        Assert.True(
            _manager.DeleteTemporaryWorkspace(
                _workspace.Id));

        Assert.False(
            Directory.Exists(_workspace.RootPath));

        Assert.True(File.Exists(target));

        Assert.Equal(
            "Fake secret",
            File.ReadAllText(target));
    }

    [Fact]
    public void JunctionCleanup_TargetSurvives()
    {
        if (!OperatingSystem.IsWindows())
            return;

        string target = Path.Combine(
            _outsideDirectory,
            "private.txt");

        File.WriteAllText(target, "Fake secret");

        string junctionPath = Path.Combine(
            _workspace.RootPath,
            "junction");

        CreateJunction(
            junctionPath,
            _outsideDirectory);

        Assert.True(
            _manager.DeleteTemporaryWorkspace(
                _workspace.Id));

        Assert.False(
            Directory.Exists(_workspace.RootPath));

        Assert.True(
            Directory.Exists(_outsideDirectory));

        Assert.True(File.Exists(target));

        Assert.Equal(
            "Fake secret",
            File.ReadAllText(target));
    }

    [Fact]
    public void ReplacedWorkspaceRoot_IsDenied()
    {
        string target = Path.Combine(
            _outsideDirectory,
            "private.txt");

        File.WriteAllText(target, "Fake secret");

        Directory.Delete(
            _workspace.RootPath,
            recursive: false);

        bool linkCreated = false;

        try
        {
            Directory.CreateSymbolicLink(
                _workspace.RootPath,
                _outsideDirectory);

            linkCreated = true;

            Assert.Throws<UnauthorizedAccessException>(() =>
                _manager.DeleteTemporaryWorkspace(
                    _workspace.Id));

            Assert.True(File.Exists(target));

            Assert.Equal(
                "Fake secret",
                File.ReadAllText(target));

            Assert.NotNull(
                _manager.GetWorkspace(_workspace.Id));
        }
        finally
        {
            if (linkCreated)
            {
                if (OperatingSystem.IsWindows())
                {
                    Directory.Delete(
                        _workspace.RootPath,
                        recursive: false);
                }
                else
                {
                    File.Delete(_workspace.RootPath);
                }
            }

            Directory.CreateDirectory(
                _workspace.RootPath);
        }
    }

    [Fact]
    public void PersistentWorkspaceCleanup_IsDenied()
    {
        string projectPath = Path.Combine(
            Path.GetTempPath(),
            $"SLLM-Persistent-Test-{Guid.NewGuid():N}");

        var persistent = _manager.CreateWorkspace(
            "Persistent Test",
            projectPath);

        string filePath = Path.Combine(
            projectPath,
            "important.txt");

        try
        {
            File.WriteAllText(
                filePath,
                "Important project data");

            Assert.False(
                _manager.DeleteTemporaryWorkspace(
                    persistent.Id));

            Assert.True(Directory.Exists(projectPath));

            Assert.True(File.Exists(filePath));

            Assert.Equal(
                "Important project data",
                File.ReadAllText(filePath));

            Assert.NotNull(
                _manager.GetWorkspace(persistent.Id));
        }
        finally
        {
            _manager.UnregisterWorkspace(
                persistent.Id);

            Directory.Delete(
                projectPath,
                recursive: true);
        }
    }

    [Fact]
    public void ForeignManagerCleanup_IsDenied()
    {
        var foreignManager = new WorkspaceManager();

        string filePath = Path.Combine(
            _workspace.RootPath,
            "active-run.txt");

        File.WriteAllText(
            filePath,
            "Active agent run");

        Assert.False(
            foreignManager.DeleteTemporaryWorkspace(
                _workspace.Id));

        Assert.True(
            Directory.Exists(_workspace.RootPath));

        Assert.Equal(
            "Active agent run",
            File.ReadAllText(filePath));

        Assert.NotNull(
            _manager.GetWorkspace(_workspace.Id));
    }

    [Fact]
    public void CleanupFailure_PreservesRegistration()
    {
        if (!OperatingSystem.IsWindows())
            return;

        string filePath = Path.Combine(
            _workspace.RootPath,
            "locked.txt");

        File.WriteAllText(filePath, "Locked file");

        using (var stream = new FileStream(
                   filePath,
                   FileMode.Open,
                   FileAccess.Read,
                   FileShare.Read))
        {
            var exception = Record.Exception(() =>
                _manager.DeleteTemporaryWorkspace(
                    _workspace.Id));

            Assert.NotNull(exception);

            Assert.True(
                exception is IOException
                    or UnauthorizedAccessException);

            Assert.NotNull(
                _manager.GetWorkspace(_workspace.Id));

            Assert.True(
                Directory.Exists(_workspace.RootPath));

            Assert.True(File.Exists(filePath));

            Assert.ThrowsAny<IOException>(() =>
            {
                using var lease =
                    WorkspaceLease.Acquire(_workspace.Id);
            });
        }

        // Retry after releasing the file handle.

        Assert.True(
            _manager.DeleteTemporaryWorkspace(
                _workspace.Id));

        Assert.Null(
            _manager.GetWorkspace(_workspace.Id));

        Assert.False(
            Directory.Exists(_workspace.RootPath));
    }

    [Fact]
    public void ActiveWorkspace_HoldsLease()
    {
        Assert.ThrowsAny<IOException>(() =>
        {
            using var lease =
                WorkspaceLease.Acquire(_workspace.Id);
        });
    }

    [Fact]
    public void SuccessfulCleanup_ReleasesLease()
    {
        Assert.True(
            _manager.DeleteTemporaryWorkspace(
                _workspace.Id));

        using var lease =
            WorkspaceLease.Acquire(_workspace.Id);

        Assert.True(lease.IsHeld);
    }

    public void Dispose()
    {
        if (_manager.GetWorkspace(_workspace.Id) != null)
        {
            _manager.DeleteTemporaryWorkspace(
                _workspace.Id);
        }

        if (Directory.Exists(_outsideDirectory))
        {
            // This directory belongs exclusively to the test.
            Directory.Delete(
                _outsideDirectory,
                recursive: true);
        }
    }
}