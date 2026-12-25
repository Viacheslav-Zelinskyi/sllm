using System.ComponentModel;
using System.Text;
using System.Text.Json;
using SLLM.Core.Security.FileSystem;
using SLLM.Core.Tools.Models;
using SLLM.Core.Workspaces;
using SLLM.Core.Workspaces.Models;

namespace SLLM.Core.Tools.BuiltIn;

public sealed class ReadFileTool(
    WorkspaceManager workspaceManager,
    ISecureFileSystem fileSystem)
    : WorkspaceToolBase(workspaceManager)
{
    private readonly ISecureFileSystem _fileSystem =
        fileSystem ?? throw new ArgumentNullException(
            nameof(fileSystem));

    public const string ToolName = "read_file";

    private const int MaxToolOutputBytes = 64 * 1024;

    private static readonly UTF8Encoding TextEncoding =
        new(
            encoderShouldEmitUTF8Identifier: false,
            throwOnInvalidBytes: true);

    public override ToolDefinition Definition { get; } = new(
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

        if (string.IsNullOrWhiteSpace(path) ||
            Path.IsPathRooted(path))
        {
            return ToolResult.Fail(
                "invalid_path",
                "Only relative file paths are allowed.");
        }

        try
        {
            byte[] content = _fileSystem.ReadAllBytes(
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

            return ToolResult.Ok(
                FormatWithLineNumbers(text.TrimStart('\uFEFF')));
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

    private static string FormatWithLineNumbers(string content)
    {
        string[] lines = content.Split('\n');

        int count = content.Length == 0
            ? 0
            : lines.Length - (content.EndsWith('\n') ? 1 : 0);

        var builder = new StringBuilder();

        builder.AppendLine($"Total lines: {count}");
        builder.AppendLine();

        for (int i = 0; i < count; i++)
        {
            builder
                .Append(i + 1)
                .Append(" | ")
                .AppendLine(lines[i].TrimEnd('\r'));
        }

        return builder.ToString();
    }
}