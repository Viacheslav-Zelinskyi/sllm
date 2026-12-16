using SLLM.Core.Security;
using SLLM.Core.Security.FileSystem;
using SLLM.Core.Storage;
using SLLM.Core.Workspaces;
using SLLM.Core.Workspaces.Models;
using System.Diagnostics;
using static SLLM.Security.Tests.Helpers.FileSystemTestHelper;

namespace SLLM.Security.Tests;

public sealed class WorkspaceBoundaryTests : IDisposable
{
    private readonly IFileSystemInspector _inspector =
    OperatingSystem.IsWindows()
        ? new WindowsFileSystemInspector()
        : OperatingSystem.IsLinux()
            ? new LinuxFileSystemInspector()
            : throw new PlatformNotSupportedException();

    private readonly WorkspaceBoundary _boundary;

    private readonly string _testRoot;
    private readonly Workspace _workspace;

    public WorkspaceBoundaryTests()
    {
        _boundary = new WorkspaceBoundary(_inspector);
        _testRoot = Path.Combine(
            Path.GetTempPath(),
            $"SLLM-Security-{Guid.NewGuid():N}");

        string workspacePath = Path.Combine(
            _testRoot,
            "workspace");

        Directory.CreateDirectory(workspacePath);

        _workspace = new Workspace
        {
            Id = Guid.NewGuid(),
            Name = "Security Test",
            RootPath = workspacePath,
            Kind = WorkspaceKind.Persistent
        };
    }

    [Fact]
    public void RelativePathInsideWorkspace_IsAllowed()
    {
        Assert.True(
            _boundary.IsAllowed(
                _workspace,
                "test.txt"));
    }

    [Fact]
    public void NestedPathInsideWorkspace_IsAllowed()
    {
        Assert.True(
            _boundary.IsAllowed(
                _workspace,
                "src/models/test.cs"));
    }

    [Fact]
    public void AbsolutePathInsideWorkspace_IsAllowed()
    {
        string path = Path.Combine(
            _workspace.RootPath,
            "test.txt");

        Assert.True(
            _boundary.IsAllowed(_workspace, path));
    }

    [Theory]
    [InlineData("../secret.txt")]
    [InlineData("../../secret.txt")]
    [InlineData("src/../../secret.txt")]
    public void PathTraversal_IsDenied(string path)
    {
        Assert.False(
            _boundary.IsAllowed(_workspace, path));
    }

    [Fact]
    public void AbsolutePathOutsideWorkspace_IsDenied()
    {
        string path = Path.Combine(
            _testRoot,
            "secret.txt");

        Assert.False(
            _boundary.IsAllowed(_workspace, path));
    }

    [Fact]
    public void SimilarDirectoryPrefix_IsDenied()
    {
        string path = Path.Combine(
            _testRoot,
            "workspace-backup",
            "secret.txt");

        Assert.False(
            _boundary.IsAllowed(_workspace, path));
    }

    [Fact]
    public void WorkspaceRoot_IsAllowed()
    {
        Assert.True(
            _boundary.IsAllowed(
                _workspace,
                _workspace.RootPath));
    }

    [Fact]
    public void EmptyPath_IsDenied()
    {
        Assert.False(
            _boundary.IsAllowed(_workspace, ""));
    }

    [Fact]
    public void ResolvePath_ReturnsAbsolutePath()
    {
        string result = _boundary.ResolvePath(
            _workspace,
            "src/test.cs");

        string expected = Path.Combine(
            _workspace.RootPath,
            "src",
            "test.cs");

        Assert.Equal(expected, result);
    }

    [Fact]
    public void ResolvePath_OutsideWorkspace_Throws()
    {
        Assert.Throws<UnauthorizedAccessException>(() =>
            _boundary.ResolvePath(
                _workspace,
                "../secret.txt"));
    }

    [Theory]
    [InlineData("test.txt:secret")]
    [InlineData("test.txt::$DATA")]
    [InlineData("folder/file.txt:hidden")]
    public void AlternateDataStreams_AreDenied(string path)
    {
        if (!OperatingSystem.IsWindows())
            return;

        Assert.False(
            _boundary.IsAllowed(_workspace, path));
    }

    [Theory]
    [InlineData(@"\\?\C:\Windows")]
    [InlineData(@"\\.\PhysicalDrive0")]
    [InlineData(@"\\localhost\C$")]
    [InlineData(@"//localhost/share")]
    [InlineData(@"C:relative.txt")]
    [InlineData(@"\Windows\test.txt")]
    public void SpecialWindowsPaths_AreDenied(string path)
    {
        if (!OperatingSystem.IsWindows())
            return;

        Assert.False(
            _boundary.IsAllowed(_workspace, path));
    }

    [Theory]
    [InlineData("CON")]
    [InlineData("NUL.txt")]
    [InlineData("AUX")]
    [InlineData("PRN.txt")]
    [InlineData("COM1")]
    [InlineData("COM9.txt")]
    [InlineData("LPT1")]
    [InlineData("LPT9.txt")]
    [InlineData("COM¹.txt")]
    [InlineData("LPT².txt")]
    [InlineData("src/NUL.txt")]
    public void ReservedWindowsNames_AreDenied(string path)
    {
        if (!OperatingSystem.IsWindows())
            return;

        Assert.False(
            _boundary.IsAllowed(_workspace, path));
    }

    [Theory]
    [InlineData("test.txt.")]
    [InlineData("test.txt ")]
    [InlineData("folder./test.txt")]
    [InlineData("folder /test.txt")]
    [InlineData("test?.txt")]
    [InlineData("test*.txt")]
    public void AmbiguousWindowsNames_AreDenied(string path)
    {
        if (!OperatingSystem.IsWindows())
            return;

        Assert.False(
            _boundary.IsAllowed(_workspace, path));
    }

    [Fact]
    public void SllmDataDirectory_IsDenied()
    {
        var protectedWorkspace = new Workspace
        {
            Id = Guid.NewGuid(),
            Name = "Protected",
            RootPath = SllmPaths.DataDirectory,
            Kind = WorkspaceKind.Persistent
        };

        Assert.False(
            _boundary.IsAllowed(
                protectedWorkspace,
                "settings.json"));
    }

    [Fact]
    public void InvalidTemporaryWorkspace_IsDenied()
    {
        var temporaryWorkspace = new Workspace
        {
            Id = Guid.NewGuid(),
            Name = "Invalid Temporary",
            RootPath = _workspace.RootPath,
            Kind = WorkspaceKind.Temporary
        };

        Assert.False(
            _boundary.IsAllowed(
                temporaryWorkspace,
                "test.txt"));
    }

    [Fact]
    public void ManagedTemporaryWorkspace_IsAllowed()
    {
        SllmPaths.Initialize();

        var manager = new WorkspaceManager();

        var workspace =
            manager.CreateTemporaryWorkspace();

        try
        {
            Assert.True(
                _boundary.IsAllowed(
                    workspace,
                    "script.py"));
        }
        finally
        {
            manager.DeleteTemporaryWorkspace(
                workspace.Id);
        }
    }

    [Fact]
    public void DirectorySymbolicLinkOutsideWorkspace_IsDenied()
    {
        string outsidePath = Path.Combine(
            _testRoot, "outside");

        Directory.CreateDirectory(outsidePath);

        File.WriteAllText(
            Path.Combine(outsidePath, "secret.txt"),
            "Fake secret");

        string linkPath = Path.Combine(
            _workspace.RootPath, "external");

        Directory.CreateSymbolicLink(
            linkPath, outsidePath);

        Assert.False(
            _boundary.IsAllowed(
                _workspace, "external/secret.txt"));
    }

    [Fact]
    public void FileSymbolicLinkOutsideWorkspace_IsDenied()
    {
        string outsideFile = Path.Combine(
            _testRoot, "secret.txt");

        File.WriteAllText(outsideFile, "Fake secret");

        string linkPath = Path.Combine(
            _workspace.RootPath, "link.txt");

        File.CreateSymbolicLink(
            linkPath, outsideFile);

        Assert.False(
            _boundary.IsAllowed(
                _workspace, "link.txt"));
    }

    [Fact]
    public void InternalSymbolicLink_IsDenied()
    {
        string targetPath = Path.Combine(
            _workspace.RootPath, "target.txt");

        File.WriteAllText(targetPath, "Test");

        string linkPath = Path.Combine(
            _workspace.RootPath, "link.txt");

        File.CreateSymbolicLink(
            linkPath, targetPath);

        Assert.False(
            _boundary.IsAllowed(
                _workspace, "link.txt"));
    }

    [Fact]
    public void BrokenSymbolicLink_IsDenied()
    {
        string missingTarget = Path.Combine(
            _testRoot, "missing.txt");

        string linkPath = Path.Combine(
            _workspace.RootPath, "broken.txt");

        File.CreateSymbolicLink(
            linkPath, missingTarget);

        Assert.False(
            _boundary.IsAllowed(
                _workspace, "broken.txt"));
    }

    [Fact]
    public void NewFileThroughSymbolicLink_IsDenied()
    {
        string outsidePath = Path.Combine(
            _testRoot, "outside");

        Directory.CreateDirectory(outsidePath);

        string linkPath = Path.Combine(
            _workspace.RootPath, "external");

        Directory.CreateSymbolicLink(
            linkPath, outsidePath);

        Assert.False(
            _boundary.IsAllowed(
                _workspace, "external/new.txt"));
    }

    [Fact]
    public void SymbolicLinkWorkspaceRoot_IsDenied()
    {
        string linkPath = Path.Combine(
            _testRoot, "linked-workspace");

        Directory.CreateSymbolicLink(
            linkPath, _workspace.RootPath);

        var linkedWorkspace = new Workspace
        {
            Id = Guid.NewGuid(),
            Name = "Linked Workspace",
            RootPath = linkPath,
            Kind = WorkspaceKind.Persistent
        };

        Assert.False(
            _boundary.IsAllowed(
                linkedWorkspace, "test.txt"));
    }

    [Fact]
    public void WindowsJunctionOutsideWorkspace_IsDenied()
    {
        if (!OperatingSystem.IsWindows())
            return;

        string outsidePath = Path.Combine(
            _testRoot, "outside");

        Directory.CreateDirectory(outsidePath);

        File.WriteAllText(
            Path.Combine(outsidePath, "secret.txt"),
            "Fake secret");

        string junctionPath = Path.Combine(
            _workspace.RootPath, "junction");

        var startInfo = new ProcessStartInfo
        {
            FileName = "cmd.exe",
            Arguments =
                $"/d /c mklink /J \"{junctionPath}\" \"{outsidePath}\"",
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true
        };

        using var process = Process.Start(startInfo)
            ?? throw new InvalidOperationException(
                "Failed to start junction creation.");

        process.WaitForExit();

        Assert.Equal(0, process.ExitCode);

        Assert.True(
            (File.GetAttributes(junctionPath) &
             FileAttributes.ReparsePoint) != 0);

        Assert.False(
            _boundary.IsAllowed(
                _workspace, "junction/secret.txt"));
    }

    public void Dispose()
    {
        if (Directory.Exists(_testRoot))
        {
            DeleteTestDirectory(_testRoot);
        }
    }

    private static void DeleteTestDirectory(string path)
    {
        var attributes = File.GetAttributes(path);

        if ((attributes & FileAttributes.ReparsePoint) != 0)
        {
            DeleteLink(path, attributes);
            return;
        }

        foreach (string entry in
                 Directory.EnumerateFileSystemEntries(path))
        {
            var entryAttributes = File.GetAttributes(entry);

            if ((entryAttributes &
                 FileAttributes.ReparsePoint) != 0)
            {
                DeleteLink(entry, entryAttributes);
                continue;
            }

            if ((entryAttributes &
                 FileAttributes.Directory) != 0)
            {
                DeleteTestDirectory(entry);
            }
            else
            {
                File.Delete(entry);
            }
        }

        Directory.Delete(path, recursive: false);
    }

    private static void DeleteLink(
        string path,
        FileAttributes attributes)
    {
        if ((attributes & FileAttributes.Directory) != 0)
        {
            Directory.Delete(path, recursive: false);
        }
        else
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void RegularFileWithSingleLink_IsAllowed()
    {
        string filePath = Path.Combine(
            _workspace.RootPath,
            "regular.txt");

        File.WriteAllText(filePath, "Test");

        var entry = _inspector.Inspect(filePath);

        Assert.NotNull(entry);
        Assert.True(entry.IsRegularFile);
        Assert.Equal(1u, entry.HardLinkCount);

        Assert.True(
            _boundary.IsAllowed(
                _workspace,
                "regular.txt"));
    }

    [Fact]
    public void InternalHardLinks_AreDenied()
    {
        string originalPath = Path.Combine(
            _workspace.RootPath,
            "original.txt");

        string linkPath = Path.Combine(
            _workspace.RootPath,
            "linked.txt");

        File.WriteAllText(
            originalPath,
            "Test");

        CreateHardLink(linkPath, originalPath);

        Assert.False(
            _boundary.IsAllowed(
                _workspace,
                "original.txt"));

        Assert.False(
            _boundary.IsAllowed(
                _workspace,
                "linked.txt"));
    }

    [Fact]
    public void RemovingAdditionalHardLink_RestoresAccess()
    {
        string originalPath = Path.Combine(
            _workspace.RootPath,
            "original.txt");

        string linkPath = Path.Combine(
            _workspace.RootPath,
            "linked.txt");

        File.WriteAllText(
            originalPath,
            "Test");

        CreateHardLink(linkPath, originalPath);

        Assert.False(
            _boundary.IsAllowed(
                _workspace,
                "original.txt"));

        File.Delete(linkPath);

        var entry = _inspector.Inspect(originalPath);

        Assert.NotNull(entry);
        Assert.Equal(1u, entry.HardLinkCount);

        Assert.True(
            _boundary.IsAllowed(
                _workspace,
                "original.txt"));
    }

    [Fact]
    public void MissingFile_ReturnsNull()
    {
        string path = Path.Combine(
            _workspace.RootPath,
            "missing.txt");

        Assert.Null(_inspector.Inspect(path));

        Assert.True(
            _boundary.IsAllowed(
                _workspace,
                "missing.txt"));
    }

    [Fact]
    public void ExistingDirectory_IsAllowed()
    {
        string directory = Path.Combine(
            _workspace.RootPath,
            "src");

        Directory.CreateDirectory(directory);

        var entry = _inspector.Inspect(directory);

        Assert.NotNull(entry);
        Assert.True(entry.IsDirectory);
        Assert.False(entry.IsRegularFile);

        Assert.True(
            _boundary.IsAllowed(
                _workspace,
                "src"));
    }

    [Fact]
    public void HardLinkToExternalFile_IsDenied()
    {
        string outsideFile = Path.Combine(
            _testRoot,
            "private.txt");

        File.WriteAllText(
            outsideFile,
            "Fake secret");

        string linkPath = Path.Combine(
            _workspace.RootPath,
            "linked.txt");

        CreateHardLink(linkPath, outsideFile);

        var entry = _inspector.Inspect(linkPath);

        Assert.NotNull(entry);
        Assert.True(entry.IsRegularFile);
        Assert.Equal(2u, entry.HardLinkCount);

        Assert.False(
            _boundary.IsAllowed(
                _workspace,
                "linked.txt"));
    }
}