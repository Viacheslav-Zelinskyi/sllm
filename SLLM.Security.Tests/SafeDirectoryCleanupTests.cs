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