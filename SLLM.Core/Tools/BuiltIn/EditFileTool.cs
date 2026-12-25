using System.Text;
using System.Text.Json;
using SLLM.Core.Models.Events;
using SLLM.Core.Security.FileSystem;
using SLLM.Core.Tools.Helpers;
using SLLM.Core.Tools.Models;
using SLLM.Core.Workspaces;
using SLLM.Core.Workspaces.Models;

namespace SLLM.Core.Tools.BuiltIn;

public sealed class EditFileTool(
    WorkspaceManager workspaceManager,
    ISecureFileSystem fileSystem)
    : WorkspaceToolBase(workspaceManager)
{
    private readonly ISecureFileSystem _fileSystem =
        fileSystem ?? throw new ArgumentNullException(
            nameof(fileSystem));

    public const string ToolName = "edit_file";

    private const int MaxFileContentBytes = 64 * 1024;

    private static readonly UTF8Encoding TextEncoding =
        new(
            encoderShouldEmitUTF8Identifier: false,
            throwOnInvalidBytes: true);

    public override ToolDefinition Definition { get; } = new(
        Name: ToolName,
        Description:
        "Replace a range of lines in a UTF-8 text file inside " +
        "the active workspace. Use a relative path. " +
        "Line numbers are 1-based and inclusive. " +
        "Maximum file size is 64 KiB." +
        "Read the file before editing and use the exact line numbers " +
        "returned by read_file. Replace only the necessary lines. " +
        "Do not include line number prefixes in replacement content.",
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

                startLine = new
                {
                    type = "integer",
                    minimum = 1,
                    description =
                        "First line to replace (inclusive, 1-based)."
                },

                endLine = new
                {
                    type = "integer",
                    minimum = 1,
                    description =
                        "Last line to replace (inclusive, 1-based)."
                },

                content = new
                {
                    type = "string",
                    description =
                        "Replacement content for the specified line range. " +
                        "Use an empty string to delete the selected lines. " +
                        "Include a trailing newline if more lines follow."
                }
            },

            required = new[]
            {
                "path",
                "startLine",
                "endLine",
                "content"
            },

            additionalProperties = false
        }));

    protected override ToolResult ExecuteCore(
        JsonElement arguments,
        Workspace workspace,
        CancellationToken cancellationToken)
    {
        if (arguments.EnumerateObject().Count() != 4 ||
            !arguments.TryGetProperty("path", out var pathProperty) ||
            pathProperty.ValueKind != JsonValueKind.String ||
            !arguments.TryGetProperty("content", out var contentProperty) ||
            contentProperty.ValueKind != JsonValueKind.String ||
            !arguments.TryGetProperty("startLine", out var startLineProperty) ||
            startLineProperty.ValueKind != JsonValueKind.Number ||
            !startLineProperty.TryGetInt32(out int startLine) ||
            !arguments.TryGetProperty("endLine", out var endLineProperty) ||
            endLineProperty.ValueKind != JsonValueKind.Number ||
            !endLineProperty.TryGetInt32(out int endLine))
        {
            return ToolResult.Fail(
                "invalid_arguments",
                "Expected a relative file path, startLine, " +
                "endLine and replacement content.");
        }

        var path = pathProperty.GetString();
        var content = contentProperty.GetString()!;

        if (startLine < 1 || endLine < startLine)
        {
            return ToolResult.Fail(
                "invalid_line_range",
                "Expected 1 <= startLine <= endLine.");
        }

        if (string.IsNullOrWhiteSpace(path) ||
            Path.IsPathRooted(path))
        {
            return ToolResult.Fail(
                "invalid_path",
                "Only relative file paths are allowed.");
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
            if (TextEncoding.GetByteCount(content) > MaxFileContentBytes)
            {
                return ToolResult.Fail(
                    "content_too_large",
                    "Maximum file size is 64 KiB.");
            }

            FileChangeObservation? observation = null;

            _fileSystem.EditFile(
                workspace,
                path,
                originalBytes =>
                {
                    var originalText =
                        TextEncoding.GetString(originalBytes);

                    var updatedText = TextEditor.ReplaceLines(
                        originalText,
                        startLine,
                        endLine,
                        content);

                    if (TextEncoding.GetByteCount(updatedText) >
                        MaxFileContentBytes)
                    {
                        throw new IOException(
                            "File size limit exceeded.");
                    }

                    var updatedBytes = TextEncoding.GetBytes(updatedText);

                    observation = FileChangeObserver.ObserveEdit(
                        path,
                        originalText,
                        updatedText,
                        content,
                        startLine,
                        endLine);

                    return updatedBytes;
                },
                cancellationToken);

            return ToolResult.Ok(
                    $"Successfully replaced lines {startLine}-{endLine} " +
                    $"in '{path}'.") with
                {
                    FileChange = observation
                };
        }
        catch (EncoderFallbackException)
        {
            return ToolResult.Fail(
                "unsupported_encoding",
                "The provided content cannot be encoded as UTF-8.");
        }
        catch (DecoderFallbackException)
        {
            return ToolResult.Fail(
                "unsupported_encoding",
                "The original file is not valid UTF-8 text.");
        }
        catch (ArgumentOutOfRangeException)
        {
            return ToolResult.Fail(
                "invalid_line_range",
                "Requested lines 12-15, but the file contains only 8 lines.");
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
                "edit_failed",
                "The requested file could not be edited.");
        }
    }
}