using SLLM.Core.Models.Events;

namespace SLLM.Core.Tools.Helpers;

internal static class FileChangeObserver
{
    private const int MaxPreviewLines = 32;
    private const int MaxPreviewChars = 4096;

    public static FileChangeObservation ObserveCreation(
        string path,
        string content)
    {
        if (IsBinary(content))
        {
            return new(
                path,
                FileChangeKind.Created,
                FilePreviewKind.Binary,
                null,
                null);
        }

        return new(
            path,
            FileChangeKind.Created,
            FilePreviewKind.Text,
            CountLines(content),
            0,
            MissingFinalNewline: HasMissingFinalNewline(content),
            AddedContent: GetPreviewLines(content),
            RemovedContent: []);
    }

    public static FileChangeObservation ObserveEdit(
        string path,
        string originalContent,
        string updatedContent,
        string replacementContent,
        int startLine,
        int endLine)
    {
        if (IsBinary(originalContent) || IsBinary(updatedContent))
        {
            return new(
                path,
                FileChangeKind.Modified,
                FilePreviewKind.Binary,
                null,
                null);
        }

        bool changed = !string.Equals(
            originalContent,
            updatedContent,
            StringComparison.Ordinal);

        return new(
            path,
            FileChangeKind.Modified,
            FilePreviewKind.Text,
            changed ? CountLines(replacementContent) : 0,
            changed ? endLine - startLine + 1 : 0,
            MissingFinalNewline: HasMissingFinalNewline(updatedContent),
            AddedContent: changed
                ? GetPreviewLines(replacementContent)
                : [],
            RemovedContent: changed
                ? GetPreviewLines(
                    originalContent,
                    startLine,
                    endLine - startLine + 1)
                : []);
    }

    private static bool IsBinary(string content)
    {
        return content.Any(c =>
            char.IsControl(c) &&
            c is not ('\r' or '\n' or '\t'));
    }

    private static bool HasMissingFinalNewline(string content)
    {
        return content.Length > 0 &&
               content[^1] != '\n';
    }

    private static int CountLines(string content)
    {
        return content.Count(c => c == '\n') +
               (HasMissingFinalNewline(content) ? 1 : 0);
    }

    private static IReadOnlyList<string> GetPreviewLines(
        string content,
        int startLine = 1,
        int count = MaxPreviewLines)
    {
        var result = new List<string>();

        int currentLine = 1;
        int offset = 0;
        int totalChars = 0;

        int limit = Math.Min(count, MaxPreviewLines);

        while (offset < content.Length &&
               result.Count < limit)
        {
            int newline = content.IndexOf('\n', offset);

            int end = newline >= 0
                ? newline
                : content.Length;

            int length = end - offset;

            if (newline >= 0 &&
                length > 0 &&
                content[end - 1] == '\r')
            {
                length--;
            }

            if (currentLine >= startLine)
            {
                if (length > MaxPreviewChars - totalChars)
                    break;

                result.Add(content.Substring(offset, length));
                totalChars += length;
            }

            currentLine++;

            offset = newline >= 0
                ? newline + 1
                : content.Length;
        }

        return result.AsReadOnly();
    }
}