namespace SLLM.Core.Tools.Helpers;

internal static class TextEditor
{
    public static string ReplaceLines(
        string content,
        int startLine,
        int endLine,
        string newContent)
    {
        if (startLine < 1 || endLine < startLine)
            throw new ArgumentOutOfRangeException(nameof(startLine));

        var offsets = new List<int>();

        if (content.Length > 0)
            offsets.Add(0);

        for (int i = 0; i < content.Length; i++)
        {
            if (content[i] == '\n' &&
                i + 1 < content.Length)
            {
                offsets.Add(i + 1);
            }
        }

        if (endLine > offsets.Count)
            throw new ArgumentOutOfRangeException(nameof(endLine));

        int startOffset = offsets[startLine - 1];

        int endOffset = endLine < offsets.Count
            ? offsets[endLine]
            : content.Length;

        if (endOffset < content.Length &&
            newContent.Length > 0 &&
            !newContent.EndsWith('\n'))
        {
            throw new ArgumentException(
                "Replacement must end with a newline.",
                nameof(newContent));
        }

        return string.Concat(
            content.AsSpan(0, startOffset),
            newContent.AsSpan(),
            content.AsSpan(endOffset));
    }
}