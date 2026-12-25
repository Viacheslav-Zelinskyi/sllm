using Microsoft.Win32.SafeHandles;
using SLLM.Core.Security.FileSystem.Native;
using SLLM.Core.Workspaces.Models;

namespace SLLM.Core.Security.FileSystem;

public sealed class WindowsSecureFileSystem(WorkspaceBoundary boundary)
    : ISecureFileSystem
{
    private readonly WorkspaceBoundary _boundary =
        boundary ?? throw new ArgumentNullException(nameof(boundary));

    public byte[] ReadAllBytes(
        Workspace workspace,
        string path,
        CancellationToken cancellationToken = default)
    {
        return ExecuteFileOperation(
            workspace,
            path,
            (parent, segment, token) =>
            {
                using var handle = WindowsFileNative.OpenRelative(
                    parent,
                    segment);

                ValidateFile(handle);

                return ReadHandle(handle, token);
            },
            cancellationToken);
    }

    public void CreateFile(
        Workspace workspace,
        string path,
        ReadOnlyMemory<byte> content = default,
        CancellationToken cancellationToken = default)
    {
        ExecuteFileOperation(
            workspace,
            path,
            (parent, segment, token) =>
            {
                token.ThrowIfCancellationRequested();

                using var handle = WindowsFileNative.CreateFile(
                    parent,
                    segment);

                ValidateFile(handle);

                RandomAccess.Write(handle, content.Span, fileOffset: 0);
            },
            cancellationToken);
    }

    public void EditFile(
        Workspace workspace,
        string path,
        Func<byte[], byte[]> transform,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(transform);

        ExecuteFileOperation(
            workspace,
            path,
            (parent, segment, token) =>
            {
                using var handle = WindowsFileNative.OpenForEdit(
                    parent,
                    segment);
                
                ValidateFile(handle);
                var original = ReadHandle(handle, token);
                var updated = transform(original);

                token.ThrowIfCancellationRequested();

                RandomAccess.Write(handle, updated, fileOffset: 0);
                RandomAccess.SetLength(handle, updated.Length);
            },
            cancellationToken);
    }

    private (string VolumeRoot, string[] Segments) ResolvePathSegments(
        Workspace workspace,
        string path,
        CancellationToken cancellationToken)
    {
        if (!OperatingSystem.IsWindows())
            throw new PlatformNotSupportedException();

        cancellationToken.ThrowIfCancellationRequested();

        ArgumentNullException.ThrowIfNull(path);

        if (path.Length > SecureFileSystemLimits.MaxPathLength)
            throw new IOException("Path length limit exceeded.");

        string resolvedPath = _boundary.ResolvePath(workspace, path);

        string volumeRoot = Path.GetPathRoot(resolvedPath)
                            ?? throw new IOException("Invalid volume root.");

        ValidateVolumeRoot(volumeRoot);

        string relativePath = Path.GetRelativePath(
            volumeRoot,
            resolvedPath);

        string[] segments = relativePath.Split(
            Path.DirectorySeparatorChar,
            StringSplitOptions.RemoveEmptyEntries);

        if (segments.Length == 0 ||
            segments.Length > SecureFileSystemLimits.MaxPathDepth)
        {
            throw new IOException("Path depth limit exceeded.");
        }

        return (volumeRoot, segments);
    }

    private void ExecuteFileOperation(
        Workspace workspace,
        string path,
        Action<SafeFileHandle, string, CancellationToken> operation,
        CancellationToken cancellationToken)
    {
        ExecuteFileOperation(
            workspace,
            path,
            (parent, segment, token) =>
            {
                operation(parent, segment, token);
                return true;
            },
            cancellationToken);
    }

    private T ExecuteFileOperation<T>(
        Workspace workspace,
        string path,
        Func<SafeFileHandle, string, CancellationToken, T> operation,
        CancellationToken cancellationToken)
    {
        var (volumeRoot, segments) = ResolvePathSegments(
            workspace,
            path,
            cancellationToken);

        var handles = new Stack<SafeFileHandle>(
            segments.Length);

        try
        {
            var rootHandle = WindowsFileNative.OpenVolumeRoot(
                volumeRoot);

            handles.Push(rootHandle);

            ValidateDirectory(rootHandle);

            for (int i = 0; i < segments.Length - 1; i++)
            {
                cancellationToken.ThrowIfCancellationRequested();

                var currentHandle = WindowsFileNative.OpenRelative(
                    handles.Peek(),
                    segments[i]);

                handles.Push(currentHandle);

                ValidateDirectory(currentHandle);
            }

            cancellationToken.ThrowIfCancellationRequested();

            return operation(
                handles.Peek(),
                segments[^1],
                cancellationToken);
        }
        finally
        {
            while (handles.TryPop(out var handle))
            {
                handle.Dispose();
            }
        }
    }

    private static void ValidateVolumeRoot(
        string root)
    {
        if (root.Length != 3 ||
            !char.IsAsciiLetter(root[0]) ||
            root[1] != ':' ||
            root[2] != '\\')
        {
            throw new UnauthorizedAccessException(
                "Only local drive roots are allowed.");
        }

        var drive = new DriveInfo(root);

        if (drive.DriveType != DriveType.Fixed ||
            !string.Equals(
                drive.DriveFormat,
                "NTFS",
                StringComparison.OrdinalIgnoreCase))
        {
            throw new UnauthorizedAccessException(
                "Only fixed NTFS volumes are supported.");
        }
    }

    private static void ValidateDirectory(
        SafeFileHandle handle)
    {
        var info =
            WindowsFileNative.InspectHandle(handle);

        if (!info.IsDirectory ||
            info.IsSymbolicLink)
        {
            throw new UnauthorizedAccessException(
                "Unsafe directory object.");
        }
    }

    private static void ValidateFile(
        SafeFileHandle handle)
    {
        var info =
            WindowsFileNative.InspectHandle(handle);

        if (!info.IsRegularFile ||
            info.IsSymbolicLink ||
            info.HardLinkCount != 1)
        {
            throw new UnauthorizedAccessException(
                "Unsafe file object.");
        }
    }

    private static byte[] ReadHandle(
        SafeFileHandle handle,
        CancellationToken cancellationToken)
    {
        long length = RandomAccess.GetLength(handle);

        if (length < 0 ||
            length > SecureFileSystemLimits.MaxReadBytes)
        {
            throw new IOException(
                "File size limit exceeded.");
        }

        var result = new byte[(int)length];

        int totalRead = 0;

        while (totalRead < result.Length)
        {
            cancellationToken
                .ThrowIfCancellationRequested();

            int read = RandomAccess.Read(
                handle,
                result.AsSpan(totalRead),
                totalRead);

            if (read == 0)
            {
                throw new EndOfStreamException(
                    "File ended unexpectedly.");
            }

            totalRead += read;
        }

        cancellationToken.ThrowIfCancellationRequested();

        return result;
    }
}