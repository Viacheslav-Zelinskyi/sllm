using SLLM.Core.Models.Events;
using Terminal.Gui.Drawing;

namespace SLLM.Cli.Rendering;

internal sealed class TuiExecutionTrace
{
    internal sealed class Entry
    {
        internal bool Expanded;
        internal string Label = "";
        internal string Details = "";
        internal FileChangeObservation? File;
        internal UsageEvent? Usage;
        internal bool HasReasoning;
        internal TimeSpan Started;
    }

    internal readonly List<Entry> Entries = [];
    internal readonly Dictionary<int, Entry> Tools = [];
    internal Entry? Iteration;
    internal bool Expanded = true;
    internal bool IsComplete;
    internal string Progress = "Starting";
    internal Guid UserMessageId;
    internal string Summary => IsComplete ? Progress : $"Running · {Progress}";

    internal void EndIteration(string outcome, TimeSpan elapsed)
    {
        if (Iteration is not { } entry)
            return;
        entry.Label += $" · {outcome} · {(elapsed - entry.Started).TotalSeconds:F2}s";
        Iteration = null;
    }

    internal static IEnumerable<(string Text, Color Color)> FileLines(
        FileChangeObservation file)
    {
        var path = TerminalText.Safe(file.RelativePath, true);
        var diffPath = path.Replace('\\', '/');

        yield return ($"{file.Kind} · {path}", TuiTheme.Text);

        if (file.Preview != FilePreviewKind.Text ||
            file.AddedLines is not int added ||
            file.RemovedLines is not int removed)
        {
            yield return (
                file.Preview == FilePreviewKind.Binary
                    ? "Binary content · no text diff"
                    : "No verified text diff",
                TuiTheme.Secondary);

            yield break;
        }

        yield return (
            $"+{added} / −{removed}",
            TuiTheme.Secondary);

        if (added == 0 && removed == 0)
            yield break;

        yield return (
            file.Kind == FileChangeKind.Created
                ? "--- /dev/null"
                : $"--- a/{diffPath}",
            TuiTheme.DiffRemoved);

        yield return (
            file.Kind == FileChangeKind.Deleted
                ? "+++ /dev/null"
                : $"+++ b/{diffPath}",
            TuiTheme.DiffAdded);

        var removedContent = file.RemovedContent ?? [];
        var addedContent = file.AddedContent ?? [];

        foreach (var line in removedContent)
        {
            yield return (
                "-" + TerminalText.Safe(line),
                TuiTheme.DiffRemoved);
        }

        int omittedRemoved = removed - removedContent.Count;

        if (omittedRemoved > 0)
        {
            yield return (
                $"… {omittedRemoved} additional removed lines omitted",
                TuiTheme.Secondary);
        }

        foreach (var line in addedContent)
        {
            yield return (
                "+" + TerminalText.Safe(line),
                TuiTheme.DiffAdded);
        }

        int omittedAdded = added - addedContent.Count;

        if (omittedAdded > 0)
        {
            yield return (
                $"… {omittedAdded} additional added lines omitted",
                TuiTheme.Secondary);
        }

        if (file.MissingFinalNewline)
        {
            yield return (
                @"\ No newline at end of file",
                TuiTheme.Secondary);
        }
    }
}