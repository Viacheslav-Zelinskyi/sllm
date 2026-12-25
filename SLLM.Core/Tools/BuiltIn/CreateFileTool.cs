using System.ComponentModel;
using System.Text;
using System.Text.Json;
using SLLM.Core.Models.Events;
using SLLM.Core.Security.FileSystem;
using SLLM.Core.Tools.Helpers;
using SLLM.Core.Tools.Models;
using SLLM.Core.Workspaces;
using SLLM.Core.Workspaces.Models;

namespace SLLM.Core.Tools.BuiltIn;

public sealed class CreateFileTool(
    WorkspaceManager workspaceManager,
    ISecureFileSystem fileSystem)
    : WorkspaceToolBase(workspaceManager)
{
    private readonly ISecureFileSystem _fileSystem =
        fileSystem ?? throw new ArgumentNullException(
            nameof(fileSystem));

    public const string ToolName = "create_file";

    private const int MaxFileContentBytes = 64 * 1024;

    private const int ErrorFileExists = 80;

    private const int ErrorAlreadyExists = 183;

    private static readonly UTF8Encoding TextEncoding =
        new(
            encoderShouldEmitUTF8Identifier: false,
            throwOnInvalidBytes: true);

    public override ToolDefinition Definition { get; } = new(
        Name: ToolName,
        Description:
        "Create a UTF-8 text file inside the active workspace. " +
        "Use a relative path. Maximum file size is 64 KiB." +
        "Creates new files only. Cannot overwrite existing files." +
        "Use edit_file to modify an existing file.",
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
                        "UTF-8 text to write. Use an empty string to create an empty file."
                }
            },

            required = new[] { "path", "content" },

            additionalProperties = false
        }));

    protected override ToolResult ExecuteCore(
        JsonElement arguments,
        Workspace workspace,
        CancellationToken cancellationToken)
    {
        if (!arguments.TryGetProperty("path", out var pathProperty) ||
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

        try
        {
            if (content is not null &&
                TextEncoding.GetByteCount(content) > MaxFileContentBytes)
            {
                return ToolResult.Fail(
                    "content_too_large",
                    "Maximum file size is 64 KiB.");
            }

            _fileSystem.CreateFile(
                workspace,
                path,
                content is not null
                    ? TextEncoding.GetBytes(content)
                    : Array.Empty<byte>(),
                cancellationToken);

            return ToolResult.Ok("File Created") with
            {
                FileChange = FileChangeObserver.ObserveCreation(
                    path,
                    content ?? "")
            };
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
}