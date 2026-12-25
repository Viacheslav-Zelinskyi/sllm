using SLLM.Core.Workspaces.Models;

namespace SLLM.Core.Security.FileSystem;

public interface ISecureFileSystem
{
    byte[] ReadAllBytes(
        Workspace workspace,
        string path,
        CancellationToken cancellationToken = default);

    public void CreateFile(
        Workspace workspace,
        string path,
        ReadOnlyMemory<byte> content = default,
        CancellationToken cancellationToken = default);

    public void EditFile(
        Workspace workspace,
        string path,
        Func<byte[], byte[]> transform,
        CancellationToken cancellationToken = default);
}