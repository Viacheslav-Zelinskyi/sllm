using System.ComponentModel;
using System.Text;
using System.Text.Json;
using SLLM.Core.Models.Events;
using SLLM.Core.Security;
using SLLM.Core.Security.FileSystem;
using SLLM.Core.Tools.Models;
using SLLM.Core.Tools.Interfaces;
using SLLM.Core.Workspaces;

namespace SLLM.Core.Tools.BuiltIn;

public sealed class CreateFileTool(WorkspaceManager workspaceManager) : ITool
{
    public const string ToolName = "create_file";

    private const int MaxFileContentBytes = 64 * 1024;

    private const int ErrorFileExists = 80;
    
    private const int ErrorAlreadyExists = 183;
    
    private readonly WorkspaceManager _workspaceManager =
        workspaceManager ?? throw new ArgumentNullException(nameof(workspaceManager));

    private static readonly UTF8Encoding TextEncoding =
        new(
            encoderShouldEmitUTF8Identifier: false,
            throwOnInvalidBytes: true);

    public ToolDefinition Definition { get; } = new(
        Name: ToolName,
        Description:
        "Create a UTF-8 text file inside the active workspace. " +
        "Use a relative path. Maximum file size is 64 KiB.",
        Parameters: JsonSerializer.SerializeToElement(new
        {
            type = "object",

            properties = new
            {
                path = new
                {
                    type = "string",

                    description =
                        "File path relative to the workspace root."
                },

                content = new
                {
                    type = "string",

                    description =
                        "Optional content"
                }
            },

            required = new[] { "path" },

            additionalProperties = false
        }));

    public Task<ToolResult> ExecuteAsync(
        JsonElement arguments,
        ToolContext context,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        return Task.FromResult(
            Execute(arguments, context, cancellationToken));
    }

    private ToolResult Execute(
        JsonElement arguments,
        ToolContext context,
        CancellationToken cancellationToken)
    {
        if (context.WorkspaceId is not { } workspaceId)
        {
            return ToolResult.Fail(
                "workspace_required",
                "An active workspace is required.");
        }

        var workspace =
            _workspaceManager.GetWorkspace(workspaceId);

        if (workspace == null)
        {
            return ToolResult.Fail(
                "workspace_not_found",
                "The active workspace was not found.");
        }

        if (arguments.ValueKind != JsonValueKind.Object ||
            !arguments.TryGetProperty("path", out var pathProperty) ||
            pathProperty.ValueKind != JsonValueKind.String)
        {
            return ToolResult.Fail(
                "invalid_arguments",
                "Expected a relative file path.");
        }

        var path = pathProperty.GetString();
        string? content = null;

        if (arguments.TryGetProperty("content", out var property))
        {
            if (property.ValueKind != JsonValueKind.String)
            {
                return ToolResult.Fail(
                    "invalid_arguments",
                    "Content must be a string.");
            }

            content = property.GetString();
        }

        if (string.IsNullOrWhiteSpace(path) ||
            Path.IsPathRooted(path))
        {
            return ToolResult.Fail(
                "invalid_path",
                "Only relative file paths are allowed.");
        }

        if (!OperatingSystem.IsWindows())
        {
            return ToolResult.Fail(
                "platform_not_supported",
                "Secure file creation is unavailable on this platform.");
        }

        try
        {
            if (content is not null &&
                TextEncoding.GetByteCount(content) > MaxFileContentBytes)
            {
                return ToolResult.Fail(
                    "content_too_large",
                    "Maximum file size is 64 KiB.");
            }
            
            var fileSystem = new WindowsSecureFileSystem(
                new WorkspaceBoundary(
                    new WindowsFileSystemInspector()));

            fileSystem.CreateFile(
                workspace,
                path,
                content is not null 
                    ? TextEncoding.GetBytes(content) 
                    : Array.Empty<byte>(),
                cancellationToken);

            return ToolResult.Ok("File Created") with { FileChange = ObserveCreation(path, content ?? "") };
        }
        catch (EncoderFallbackException)
        {
            return ToolResult.Fail(
                "unsupported_encoding",
                "The provided content cannot be encoded as UTF-8.");
        }
        catch (UnauthorizedAccessException)
        {
            return ToolResult.Fail(
                "access_denied",
                "File access was denied.");
        }
        catch (ArgumentException)
        {
            return ToolResult.Fail(
                "invalid_path",
                "The requested path is invalid.");
        }
        catch (IOException ex) when (
            ex.InnerException is Win32Exception
            {
                NativeErrorCode: ErrorFileExists or ErrorAlreadyExists
            })
        {
            return ToolResult.Fail(
                "file_already_exists",
                "The file already exists. No changes were made.");
        }
        catch (IOException)
        {
            return ToolResult.Fail(
                "create_failed",
                "The requested file could not be created.");
        }
    }

    internal static FileChangeObservation ObserveCreation(string path, string content)
    {
        // Count exactly what was passed to the successful UTF-8 writer. Do not
        // reopen the file or retain arbitrary content in an execution trace.
        if (content.Any(c => char.IsControl(c) && c is not ('\r' or '\n' or '\t')))
            return new(path, FileChangeKind.Created, FilePreviewKind.Binary, null, null);

        bool noFinalNewline = content.Length > 0 && content[^1] != '\n';
        int lines = content.Count(c => c == '\n') + (noFinalNewline ? 1 : 0);
        return new(path, FileChangeKind.Created, FilePreviewKind.Text, lines, 0, noFinalNewline);
    }
}