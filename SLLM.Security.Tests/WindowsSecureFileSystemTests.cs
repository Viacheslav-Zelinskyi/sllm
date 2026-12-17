using SLLM.Core.Security;
using SLLM.Core.Security.FileSystem;
using SLLM.Core.Workspaces.Models;
using Xunit;

using static SLLM.Security.Tests.Helpers.FileSystemTestHelper;

namespace SLLM.Security.Tests;

public sealed class WindowsSecureFileSystemTests
    : IDisposable
{
    private readonly string _root;

    private readonly Workspace _workspace;

    private readonly WindowsSecureFileSystem _fileSystem;

    public WindowsSecureFileSystemTests()
    {
        _root = Path.Combine(
            Path.GetTempPath(),
            $"sllm-secure-read-{Guid.NewGuid():N}");

        _workspace = new Workspace
        {
            Id = Guid.NewGuid(),
            Name = "Secure Read Tests",
            RootPath = _root,
            Kind = WorkspaceKind.Persistent
        };

        _fileSystem = new WindowsSecureFileSystem(
            new WorkspaceBoundary(
                new WindowsFileSystemInspector()));

        Directory.CreateDirectory(_root);
    }

    [Fact]
    public void ReadExistingFile_ReturnsContent()
    {
        if (!OperatingSystem.IsWindows())
            return;

        byte[] expected = [1, 2, 3, 4, 5];

        File.WriteAllBytes(
            Path.Combine(_root, "test.bin"),
            expected);

        byte[] actual =
            _fileSystem.ReadAllBytes(
                _workspace, "test.bin");

        Assert.Equal(expected, actual);
    }

    [Fact]
    public void ReadNestedFile_ReturnsContent()
    {
        if (!OperatingSystem.IsWindows())
            return;

        string directory = Path.Combine(
            _root, "src", "models");

        Directory.CreateDirectory(directory);

        byte[] expected = [10, 20, 30];

        File.WriteAllBytes(
            Path.Combine(directory, "test.bin"),
            expected);

        byte[] actual = _fileSystem.ReadAllBytes(
            _workspace,
            Path.Combine(
                "src", "models", "test.bin"));

        Assert.Equal(expected, actual);
    }

    [Fact]
    public void ReadEmptyFile_ReturnsEmptyArray()
    {
        if (!OperatingSystem.IsWindows())
            return;

        File.WriteAllBytes(
            Path.Combine(_root, "empty.bin"),
            []);

        Assert.Empty(
            _fileSystem.ReadAllBytes(
                _workspace, "empty.bin"));
    }

    [Fact]
    public void ReadMissingFile_IsRejected()
    {
        if (!OperatingSystem.IsWindows())
            return;

        Assert.ThrowsAny<IOException>(() =>
            _fileSystem.ReadAllBytes(
                _workspace, "missing.bin"));
    }

    [Fact]
    public void ReadOversizedFile_IsRejected()
    {
        if (!OperatingSystem.IsWindows())
            return;

        string path = Path.Combine(
            _root, "large.bin");

        using (var stream = File.Create(path))
        {
            stream.SetLength(
                SecureFileSystemLimits.MaxReadBytes + 1L);
        }

        Assert.ThrowsAny<IOException>(() =>
            _fileSystem.ReadAllBytes(
                _workspace, "large.bin"));
    }

    [Fact]
    public void ReadCompleted_ReleasesFileHandle()
    {
        if (!OperatingSystem.IsWindows())
            return;

        string path = Path.Combine(
            _root, "test.bin");

        File.WriteAllBytes(path, [1, 2, 3]);

        _fileSystem.ReadAllBytes(
            _workspace, "test.bin");

        using var stream = new FileStream(
            path,
            FileMode.Open,
            FileAccess.ReadWrite,
            FileShare.None);

        Assert.True(stream.CanWrite);
    }

    [Fact]
    public void CancelledRead_IsRejected()
    {
        if (!OperatingSystem.IsWindows())
            return;

        File.WriteAllBytes(
            Path.Combine(_root, "test.bin"),
            [1, 2, 3]);

        using var cancellation =
            new CancellationTokenSource();

        cancellation.Cancel();

        Assert.ThrowsAny<OperationCanceledException>(
            () => _fileSystem.ReadAllBytes(
                _workspace,
                "test.bin",
                cancellation.Token));
    }

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(
                _root,
                recursive: true);
        }
    }
}