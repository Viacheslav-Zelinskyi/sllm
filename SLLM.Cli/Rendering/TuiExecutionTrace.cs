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

    internal static IEnumerable<(string Text, Color Color)> FileLines(FileChangeObservation file)
    {
        var path = TerminalText.Safe(file.RelativePath, true);
        yield return ($"{file.Kind} · {path}", TuiTheme.Text);
        if (file.Preview != FilePreviewKind.Text || file.Kind != FileChangeKind.Created || file.AddedLines is not int added)
        {
            yield return (file.Preview == FilePreviewKind.Binary ? "Binary content · no text diff" : "No verified text diff", TuiTheme.Secondary);
            yield break;
        }
        yield return ($"+{added} / −0 · preview with line contents withheld", TuiTheme.Secondary);
        yield return ("--- /dev/null", TuiTheme.DiffRemoved);
        yield return ($"+++ b/{path.Replace('\\', '/')}", TuiTheme.DiffAdded);
        if (added > 0)
            yield return ($"@@ -0,0 +1,{added} @@", TuiTheme.Secondary);
        for (int i = 0; i < Math.Min(added, 32); i++)
            yield return ("+[content withheld]", TuiTheme.DiffAdded);
        if (added > 32)
            yield return ($"… {added - 32} additional lines omitted", TuiTheme.Secondary);
        if (file.MissingFinalNewline)
            yield return (@"\ No newline at end of file", TuiTheme.Secondary);
    }
}