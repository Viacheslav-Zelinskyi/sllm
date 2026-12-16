using SLLM.Core.Configuration;
using SLLM.Core.Security.FileSystem;
using SLLM.Core.Storage;
using SLLM.Core.Workspaces.Models;

namespace SLLM.Core.Security;

public sealed class WorkspaceBoundary
{
    private readonly IFileSystemInspector _fileSystemInspector;

    public WorkspaceBoundary(
        IFileSystemInspector fileSystemInspector)
    {
        _fileSystemInspector = fileSystemInspector;
    }

    private static readonly StringComparison PathComparison =
        OperatingSystem.IsWindows()
            ? StringComparison.OrdinalIgnoreCase
            : StringComparison.Ordinal;

    private static readonly HashSet<string> ReservedWindowsNames =
        new(StringComparer.OrdinalIgnoreCase)
        {
            "CON", "PRN", "AUX", "NUL",
            "CONIN$", "CONOUT$",
            "COM1", "COM2", "COM3",
            "COM4", "COM5", "COM6",
            "COM7", "COM8", "COM9",
            "LPT1", "LPT2", "LPT3",
            "LPT4", "LPT5", "LPT6",
            "LPT7", "LPT8", "LPT9",
            "COM¹", "COM²", "COM³",
            "LPT¹", "LPT²", "LPT³"
        };

    public string ResolvePath(
        Workspace workspace,
        string path)
    {
        ArgumentNullException.ThrowIfNull(workspace);
        ArgumentException.ThrowIfNullOrWhiteSpace(path);

        ValidatePathSyntax(workspace.RootPath);
        ValidatePathSyntax(path);

        if (!Path.IsPathFullyQualified(workspace.RootPath))
        {
            throw new UnauthorizedAccessException(
                "Invalid workspace root.");
        }

        string rootPath = NormalizePath(
            workspace.RootPath);

        EnsureNoReparsePoints(rootPath);

        if (!Directory.Exists(rootPath))
        {
            throw new DirectoryNotFoundException(rootPath);
        }

        if (Path.IsPathRooted(path) &&
            !Path.IsPathFullyQualified(path))
        {
            throw new UnauthorizedAccessException(
                "Ambiguous rooted path.");
        }

        string fullPath = NormalizePath(
            Path.GetFullPath(path, rootPath));

        ValidatePathSyntax(fullPath);

        if (!IsWithin(fullPath, rootPath))
        {
            throw new UnauthorizedAccessException(
                "Path is outside the workspace.");
        }

        ValidateProtectedPaths(
            workspace,
            rootPath,
            fullPath);

        EnsureNoReparsePoints(fullPath);

        EnsureNoReparsePoints(fullPath);

        ValidateFileSystemEntry(rootPath);
        ValidateFileSystemEntry(fullPath);

        return fullPath;
    }

    public bool IsAllowed(
        Workspace workspace,
        string path)
    {
        try
        {
            ResolvePath(workspace, path);

            return true;
        }
        catch (Exception exception)
            when (exception is IOException
                or UnauthorizedAccessException
                or ArgumentException
                or NotSupportedException
                or DllNotFoundException
                or EntryPointNotFoundException)
        {
            return false;
        }
    }

    private static void ValidatePathSyntax(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);

        if (path.Any(char.IsControl))
        {
            throw new UnauthorizedAccessException(
                "Control characters are not allowed.");
        }

        if (OperatingSystem.IsWindows())
        {
            ValidateWindowsPath(path);
        }
    }

    private static void ValidateWindowsPath(string path)
    {
        string normalized = path.Replace('/', '\\');

        // Reject UNC, extended-length and device namespaces.
        if (normalized.StartsWith(
                @"\\",
                StringComparison.Ordinal))
        {
            throw new UnauthorizedAccessException(
                "UNC and device paths are not allowed.");
        }

        int offset = 0;

        // Allow a colon only in a conventional drive prefix.
        if (normalized.Length >= 2 &&
            char.IsAsciiLetter(normalized[0]) &&
            normalized[1] == ':')
        {
            offset = 2;
        }

        string remaining = normalized[offset..];

        if (remaining.Contains(':'))
        {
            throw new UnauthorizedAccessException(
                "Alternate data streams are not allowed.");
        }

        string[] segments = remaining.Split(
            '\\',
            StringSplitOptions.RemoveEmptyEntries);

        foreach (string segment in segments)
        {
            if (segment is "." or "..")
                continue;

            ValidateWindowsSegment(segment);
        }
    }

    private static void ValidateWindowsSegment(
        string segment)
    {
        if (segment.EndsWith(' ') ||
            segment.EndsWith('.'))
        {
            throw new UnauthorizedAccessException(
                "Trailing spaces and periods are not allowed.");
        }

        if (segment.IndexOfAny(
                Path.GetInvalidFileNameChars()) >= 0)
        {
            throw new UnauthorizedAccessException(
                "Invalid filename characters.");
        }

        int extensionIndex = segment.IndexOf('.');

        string baseName = extensionIndex >= 0
            ? segment[..extensionIndex]
            : segment;

        baseName = baseName.TrimEnd(' ');

        if (ReservedWindowsNames.Contains(baseName))
        {
            throw new UnauthorizedAccessException(
                "Reserved Windows device name.");
        }
    }

    private static void ValidateProtectedPaths(
        Workspace workspace,
        string rootPath,
        string fullPath)
    {
        string dataDirectory = NormalizePath(
            SllmPaths.DataDirectory);

        if (workspace.Kind == WorkspaceKind.Temporary)
        {
            string expectedRoot = NormalizePath(
                Path.Combine(
                    SllmPaths.TemporaryWorkspacesDirectory,
                    workspace.Id.ToString("D")));

            if (!string.Equals(
                    expectedRoot,
                    rootPath,
                    PathComparison))
            {
                throw new UnauthorizedAccessException(
                    "Invalid temporary workspace root.");
            }

            return;
        }

        if (workspace.Kind != WorkspaceKind.Persistent)
        {
            throw new UnauthorizedAccessException(
                "Unknown workspace kind.");
        }

        if (IsWithin(rootPath, dataDirectory) ||
            IsWithin(dataDirectory, rootPath) ||
            IsWithin(fullPath, dataDirectory))
        {
            throw new UnauthorizedAccessException(
                "Access to SLLM internal data is denied.");
        }
    }

    private static bool IsWithin(
        string path,
        string root)
    {
        if (string.Equals(path, root, PathComparison))
        {
            return true;
        }

        string prefix =
            Path.EndsInDirectorySeparator(root)
                ? root
                : root + Path.DirectorySeparatorChar;

        return path.StartsWith(
            prefix,
            PathComparison);
    }

    private static string NormalizePath(string path)
    {
        return Path.TrimEndingDirectorySeparator(
            Path.GetFullPath(path));
    }

    private static void EnsureNoReparsePoints(string path)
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
                        $"Reparse point detected: {current}");
                }
            }
            catch (FileNotFoundException)
            {
                // The entry may not exist yet.
            }
            catch (DirectoryNotFoundException)
            {
                // A parent directory may not exist yet.
            }

            current = Path.GetDirectoryName(current);
        }
    }

    private void ValidateFileSystemEntry(string path)
    {
        var entry = _fileSystemInspector.Inspect(path);

        if (entry == null)
        {
            // New files are allowed at validation time.
            return;
        }

        if (entry.IsSymbolicLink)
        {
            throw new UnauthorizedAccessException(
                $"Symbolic links and reparse points " +
                $"are not allowed: {path}");
        }

        if (entry.IsDirectory)
        {
            return;
        }

        if (!entry.IsRegularFile)
        {
            throw new UnauthorizedAccessException(
                $"Unsupported filesystem object: {path}");
        }

        if (entry.HardLinkCount != 1)
        {
            throw new UnauthorizedAccessException(
                $"Files must have exactly one hardlink: {path}");
        }
    }
}