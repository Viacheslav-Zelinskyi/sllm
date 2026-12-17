using SLLM.Core.Workspaces.Models;

namespace SLLM.Core.Security.FileSystem;

public interface ISecureFileSystem
{
    byte[] ReadAllBytes(
        Workspace workspace,
        string path,
        CancellationToken cancellationToken = default);
}