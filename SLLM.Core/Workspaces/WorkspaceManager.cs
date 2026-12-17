using SLLM.Core.Security.FileSystem;
using SLLM.Core.Storage;
using SLLM.Core.Workspaces.Models;

namespace SLLM.Core.Workspaces;

public sealed class WorkspaceManager
{
    private Workspace? _activeWorkspace;
    private readonly object _sync = new();

    private readonly Dictionary<Guid, Workspace>
        _temporaryWorkspaces = new();

    private readonly Dictionary<Guid, WorkspaceLease>
        _workspaceLeases = new();

    public Workspace? ActiveWorkspace
    {
        get
        {
            lock (_sync)
            {
                return _activeWorkspace;
            }
        }
    }

    private static readonly StringComparison PathComparison =
        OperatingSystem.IsWindows()
            ? StringComparison.OrdinalIgnoreCase
            : StringComparison.Ordinal;

    public Workspace RegisterWorkspace(
        string name,
        string rootPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);

        rootPath = NormalizePath(rootPath);

        lock (_sync)
        {
            if (!Directory.Exists(rootPath))
            {
                throw new DirectoryNotFoundException(rootPath);
            }

            ValidatePersistentRoot(rootPath);

            EnsureNotRegistered(rootPath);

            var workspace = new Workspace
            {
                Id = Guid.NewGuid(),
                Name = name.Trim(),
                RootPath = rootPath,
                Kind = WorkspaceKind.Persistent
            };

            SaveWorkspace(workspace);

            return workspace;
        }
    }

    public Workspace CreateWorkspace(
        string name,
        string rootPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);

        rootPath = NormalizePath(rootPath);

        lock (_sync)
        {
            ValidatePersistentRoot(rootPath);

            EnsureNotRegistered(rootPath);

            if (Directory.Exists(rootPath) ||
                File.Exists(rootPath))
            {
                throw new IOException(
                    $"Path already exists: {rootPath}");
            }

            Directory.CreateDirectory(rootPath);

            return RegisterWorkspace(name, rootPath);
        }
    }

    public Workspace? GetWorkspace(Guid id)
    {
        lock (_sync)
        {
            if (_temporaryWorkspaces.TryGetValue(
                    id, out var temporary))
            {
                return temporary;
            }

            string path = GetMetadataPath(id);

            if (!File.Exists(path))
            {
                return null;
            }

            return LoadWorkspace(id);
        }
    }

    public IReadOnlyList<Workspace> GetWorkspaces()
    {
        lock (_sync)
        {
            var workspaces = new List<Workspace>();

            foreach (string directory in
                Directory.EnumerateDirectories(
                    SllmPaths.WorkspacesDirectory))
            {
                if (!Guid.TryParse(
                        Path.GetFileName(directory),
                        out Guid id))
                {
                    continue;
                }

                string metadataPath = GetMetadataPath(id);

                if (!File.Exists(metadataPath))
                {
                    continue;
                }

                workspaces.Add(LoadWorkspace(id));
            }

            return workspaces
                .OrderBy(workspace => workspace.Name)
                .ToArray();
        }
    }

    public bool UnregisterWorkspace(Guid id)
    {
        lock (_sync)
        {
            string path = GetMetadataPath(id);

            if (!File.Exists(path))
            {
                return false;
            }

            EnsureNoReparsePoints(path);

            File.Delete(path);

            if (_activeWorkspace?.Id == id)
            {
                _activeWorkspace = null;
            }

            return true;
        }
    }

    public Workspace CreateTemporaryWorkspace()
    {
        lock (_sync)
        {
            Guid id = Guid.NewGuid();

            string rootPath =
                GetTemporaryWorkspacePath(id);

            EnsureNoReparsePoints(rootPath);

            var lease = WorkspaceLease.Acquire(id);

            try
            {
                if (Directory.Exists(rootPath) ||
                    File.Exists(rootPath))
                {
                    throw new IOException(
                        "Temporary workspace already exists.");
                }

                Directory.CreateDirectory(rootPath);

                var workspace = new Workspace
                {
                    Id = id,
                    Name = $"Temporary {id:N}",
                    RootPath = rootPath,
                    Kind = WorkspaceKind.Temporary
                };

                _temporaryWorkspaces.Add(id, workspace);
                _workspaceLeases.Add(id, lease);

                return workspace;
            }
            catch
            {
                _temporaryWorkspaces.Remove(id);
                _workspaceLeases.Remove(id);

                lease.Dispose();

                throw;
            }
        }
    }

    public bool DeleteTemporaryWorkspace(Guid id)
    {
        lock (_sync)
        {
            if (!_temporaryWorkspaces.TryGetValue(
                    id, out var workspace))
            {
                return false;
            }

            if (workspace.Kind != WorkspaceKind.Temporary)
            {
                throw new InvalidOperationException(
                    "Cannot delete a persistent workspace.");
            }

            if (!_workspaceLeases.TryGetValue(
                    id, out var lease) ||
                !lease.IsHeld)
            {
                throw new UnauthorizedAccessException(
                    "Temporary workspace lease is not held.");
            }

            string expectedPath =
                GetTemporaryWorkspacePath(id);

            if (!string.Equals(
                    workspace.RootPath,
                    expectedPath,
                    PathComparison))
            {
                throw new InvalidOperationException(
                    "Invalid temporary workspace path.");
            }

            SafeDirectoryCleanup.DeleteTemporaryWorkspace(id);

            _temporaryWorkspaces.Remove(id);
            _workspaceLeases.Remove(id);

            lease.Dispose();

            return true;
        }
    }

    private static void SaveWorkspace(Workspace workspace)
    {
        string path = GetMetadataPath(workspace.Id);

        EnsureNoReparsePoints(path);

        Directory.CreateDirectory(
            Path.GetDirectoryName(path)!);

        var store = new JsonFileStore<Workspace>(path);

        store.Save(workspace);
    }

    private static Workspace LoadWorkspace(Guid id)
    {
        string path = GetMetadataPath(id);

        EnsureNoReparsePoints(path);

        var store = new JsonFileStore<Workspace>(path);

        var workspace = store.Load();

        if (workspace.Id != id ||
            workspace.Kind != WorkspaceKind.Persistent)
        {
            throw new InvalidDataException(
                $"Invalid workspace metadata: {path}");
        }

        return workspace;
    }

    private void EnsureNotRegistered(string rootPath)
    {
        bool exists = GetWorkspaces().Any(workspace =>
            string.Equals(
                NormalizePath(workspace.RootPath),
                rootPath,
                PathComparison));

        if (exists)
        {
            throw new InvalidOperationException(
                "Workspace is already registered.");
        }
    }

    private static void ValidatePersistentRoot(string path)
    {
        string? fileSystemRoot = Path.GetPathRoot(path);

        if (string.Equals(
                path,
                fileSystemRoot,
                PathComparison))
        {
            throw new InvalidOperationException(
                "Cannot register a filesystem root.");
        }

        string dataDirectory =
            NormalizePath(SllmPaths.DataDirectory);

        if (IsWithin(path, dataDirectory) ||
            IsWithin(dataDirectory, path))
        {
            throw new InvalidOperationException(
                "Workspace cannot overlap SLLM internal data.");
        }

        EnsureNoReparsePoints(path);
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

        return path.StartsWith(prefix, PathComparison);
    }

    private static string NormalizePath(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);

        return Path.TrimEndingDirectorySeparator(
            Path.GetFullPath(path));
    }

    private static string GetMetadataPath(Guid id)
    {
        return Path.Combine(
            SllmPaths.WorkspacesDirectory,
            id.ToString("D"),
            "workspace.json");
    }

    private static string GetTemporaryWorkspacePath(Guid id)
    {
        return NormalizePath(
            Path.Combine(
                SllmPaths.TemporaryWorkspacesDirectory,
                id.ToString("D")));
    }

    private static void EnsureNoReparsePoints(string path)
    {
        string? current = NormalizePath(path);

        while (current != null)
        {
            try
            {
                var attributes =
                    File.GetAttributes(current);

                if ((attributes &
                    FileAttributes.ReparsePoint) != 0)
                {
                    throw new IOException(
                        $"Symbolic links and reparse points " +
                        $"are not allowed: {current}");
                }
            }
            catch (FileNotFoundException)
            {
                // Path does not exist yet.
            }
            catch (DirectoryNotFoundException)
            {
                // Parent does not exist yet.
            }

            current = Path.GetDirectoryName(current);
        }
    }

    public Workspace OpenWorkspace(Guid id)
    {
        lock (_sync)
        {
            var workspace = GetWorkspace(id)
                ?? throw new InvalidOperationException(
                    "Workspace was not found.");

            if (workspace.Kind != WorkspaceKind.Persistent)
            {
                throw new InvalidOperationException(
                    "Only persistent workspaces can be opened.");
            }

            if (!Directory.Exists(workspace.RootPath))
            {
                throw new DirectoryNotFoundException(
                    workspace.RootPath);
            }

            ValidatePersistentRoot(workspace.RootPath);

            _activeWorkspace = workspace;

            return workspace;
        }
    }

    public void CloseWorkspace()
    {
        lock (_sync)
        {
            _activeWorkspace = null;
        }
    }
}