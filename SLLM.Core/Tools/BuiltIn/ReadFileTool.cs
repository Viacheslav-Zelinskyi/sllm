using System.ComponentModel;
using System.Text;
using System.Text.Json;
using SLLM.Core.Security;
using SLLM.Core.Security.FileSystem;
using SLLM.Core.Tools.Models;
using SLLM.Core.Tools.Interfaces;
using SLLM.Core.Tools.Models;
using SLLM.Core.Workspaces;

namespace SLLM.Core.Tools.BuiltIn;

public sealed class ReadFileTool : ITool
{
    public const string ToolName = "read_file";

    private const int MaxToolOutputBytes = 64 * 1024;

    private readonly WorkspaceManager _workspaceManager;

    private static readonly UTF8Encoding TextEncoding =
        new(
            encoderShouldEmitUTF8Identifier: false,
            throwOnInvalidBytes: true);

    public ReadFileTool(WorkspaceManager workspaceManager)
    {
        _workspaceManager = workspaceManager;
    }

    public ToolDefinition Definition { get; } = new(
        Name: ToolName,

        Description:
            "Read a UTF-8 text file inside the active workspace. " +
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
        if (context.WorkspaceId is not Guid workspaceId)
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
            arguments.EnumerateObject().Count() != 1 ||
            !arguments.TryGetProperty("path", out var property) ||
            property.ValueKind != JsonValueKind.String)
        {
            return ToolResult.Fail(
                "invalid_arguments",
                "Expected a relative file path.");
        }

        string? path = property.GetString();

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
                "Secure file reading is unavailable on this platform.");
        }

        try
        {
            var fileSystem = new WindowsSecureFileSystem(
                new WorkspaceBoundary(
                    new WindowsFileSystemInspector()));

            byte[] content = fileSystem.ReadAllBytes(
                workspace,
                path,
                cancellationToken);

            if (content.Length > MaxToolOutputBytes)
            {
                return ToolResult.Fail(
                    "file_too_large",
                    "The file exceeds the tool output limit.");
            }

            string text = TextEncoding.GetString(content);

            if (text.Contains('\0'))
            {
                return ToolResult.Fail(
                    "unsupported_encoding",
                    "The file is not a supported text file.");
            }

            return ToolResult.Ok(text.TrimStart('\uFEFF'));
        }
        catch (DecoderFallbackException)
        {
            return ToolResult.Fail(
                "unsupported_encoding",
                "The file is not valid UTF-8 text.");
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
        catch (IOException)
        {
            return ToolResult.Fail(
                "read_failed",
                "The requested file could not be read.");
        }
        catch (Win32Exception)
        {
            return ToolResult.Fail(
                "read_failed",
                "The requested file could not be accessed.");
        }
    }
}