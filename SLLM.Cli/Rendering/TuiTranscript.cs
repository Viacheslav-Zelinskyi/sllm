using System.Text;
using Markdig;
using Markdig.Extensions.Tables;
using Markdig.Syntax;
using Markdig.Syntax.Inlines;
using Terminal.Gui.Drawing;
using Attribute = Terminal.Gui.Drawing.Attribute;

namespace SLLM.Cli.Rendering;

// Keep the unwrapped cells for finished entries. Only the live answer is parsed
// again when a batch of deltas arrives; TextView owns wrapping and selection.
internal sealed class TuiTranscript
{
    private static readonly MarkdownPipeline Pipeline = new MarkdownPipelineBuilder().UsePipeTables().DisableHtml().Build();
    private static readonly Attribute Body = TuiTheme.Ink(TuiTheme.Text);
    private static readonly Attribute Detail = TuiTheme.Ink(TuiTheme.Secondary);
    private static readonly Attribute Code = new(TuiTheme.Text, TuiTheme.Surface);
    private readonly List<List<Cell>> _history = [];
    private readonly Dictionary<int, TuiExecutionTrace> _traces = [];
    private readonly SortedDictionary<int, Action> _actions = [];
    internal TuiExecutionTrace? LiveTrace { get; set; }
    internal int? LastTraceRow { get; private set; }
    internal IEnumerable<int> TraceRows => _actions.Keys;
    internal static readonly Attribute TraceMarker = TuiTheme.Ink(TuiTheme.Accent, TextStyle.Bold);
    private readonly StringBuilder _answer = new();

    internal void Clear()
    {
        _history.Clear();
        _answer.Clear();
        _traces.Clear();
        _actions.Clear();
        LiveTrace = null;
    }

    internal void User(string text)
    {
        MessageHeading(_history, "You", TuiTheme.Secondary);
        foreach (var line in TerminalText.Safe(text).Split('\n'))
            Line(_history, line, Body);
        _history.Add([]);
    }

    internal void Append(string text) => _answer.Append(text);

    internal void FinishAnswer()
    {
        if (_answer.Length == 0)
            return;
        RenderAnswer(_history, _answer.ToString());
        _answer.Clear();
    }

    internal void Note(string text, Color? color = null)
    {
        foreach (var line in text.Split('\n'))
            Line(_history, line, TuiTheme.Ink(color ?? TuiTheme.Secondary));
        _history.Add([]);
    }

    internal void AddTrace(TuiExecutionTrace trace)
    {
        _traces[_history.Count] = trace;
        _history.Add([]); // Stable insertion slot between cached messages.
    }

    internal void RemoveTrace(TuiExecutionTrace trace)
    {
        foreach (int index in _traces.Where(pair => ReferenceEquals(pair.Value, trace)).Select(pair => pair.Key).ToArray())
            _traces.Remove(index);
    }

    internal bool Toggle(int row)
    {
        if (!_actions.TryGetValue(row, out var toggle))
            return false;
        toggle();
        return true;
    }

    internal List<List<Cell>> Snapshot()
    {
        // TextView can edit its model even when read-only (e.g. during loading).
        var lines = new List<List<Cell>>();
        _actions.Clear();
        LastTraceRow = null;
        for (int i = 0; i < _history.Count; i++)
        {
            if (_traces.TryGetValue(i, out var trace))
                RenderTrace(lines, trace);
            else
                lines.Add(new List<Cell>(_history[i]));
        }
        if (_answer.Length > 0)
            RenderAnswer(lines, _answer.ToString());
        if (LiveTrace is { } live)
            RenderTrace(lines, live);
        return lines.Count == 0 ? [[]] : lines;
    }

    private void RenderTrace(List<List<Cell>> lines, TuiExecutionTrace trace)
    {
        LastTraceRow = lines.Count;
        _actions[lines.Count] = () => trace.Expanded = !trace.Expanded;
        TraceLine(lines, "", trace.Expanded, trace.Summary, TuiTheme.Ink(TuiTheme.Accent));
        if (trace.Expanded)
        {
            foreach (var entry in trace.Entries)
            {
                _actions[lines.Count] = () => entry.Expanded = !entry.Expanded;
                TraceLine(lines, "  ", entry.Expanded, entry.Label, Detail);
                if (!entry.Expanded)
                    continue;
                if (entry.Details.Length > 0)
                    Line(lines, $"    {entry.Details}", Body);
                if (entry.Usage is { } u)
                    Line(lines, $"    Tokens · in {u.InputTokens?.ToString() ?? "—"} · out {u.OutputTokens?.ToString() ?? "—"} · reasoning {u.ReasoningTokens?.ToString() ?? "—"} · cached {u.CachedInputTokens?.ToString() ?? "—"}", Body);
                if (entry.HasReasoning)
                    Line(lines, "    Provider sent thinking output · contents withheld", Detail);
                if (entry.File is { } file)
                    foreach (var (text, color) in TuiExecutionTrace.FileLines(file))
                        Line(lines, "    " + text, TuiTheme.Ink(color));
            }
        }
        lines.Add([]);
    }

    private static void TraceLine(List<List<Cell>> lines, string indent, bool expanded, string text, Attribute ink)
    {
        var cells = Cell.ToCellList(indent + (expanded ? "▾" : "▸"), TraceMarker);
        cells.AddRange(Cell.ToCellList(" " + TerminalText.Safe(text, true), ink));
        lines.Add(cells);
    }

    private static void RenderAnswer(List<List<Cell>> lines, string text)
    {
        MessageHeading(lines, "Assistant", TuiTheme.Accent);
        foreach (var block in Markdown.Parse(TerminalText.Safe(text), Pipeline))
            RenderBlock(lines, block);
        if (lines[^1].Count != 0)
            lines.Add([]);
    }

    private static void MessageHeading(List<List<Cell>> lines, string title, Color accent)
    {
        var heading = Cell.ToCellList("▌ ", TuiTheme.Ink(accent));
        heading.AddRange(Cell.ToCellList(title, TuiTheme.Ink(TuiTheme.Text, TextStyle.Bold)));
        lines.Add(heading);
        lines.Add([]);
    }

    private static void RenderBlock(List<List<Cell>> lines, Block block, string prefix = "")
    {
        switch (block)
        {
            case CodeBlock code:
                if (code is FencedCodeBlock { Info: { Length: > 0 } language })
                    Line(lines, prefix + language, Detail);
                foreach (var line in code.Lines.ToString().Split('\n'))
                    Line(lines, prefix + "  " + line, Code);
                break;
            case ListBlock list:
                int number = int.TryParse(list.OrderedStart, out int start) ? start : 1;
                foreach (var item in list.OfType<ContainerBlock>())
                {
                    string marker = list.IsOrdered ? $"{number++}. " : "• ";
                    foreach (var child in item)
                    {
                        RenderBlock(lines, child, prefix + marker);
                        marker = new string(' ', marker.Length);
                    }
                }
                return;
            case QuoteBlock quote:
                foreach (var child in quote)
                    RenderBlock(lines, child, prefix + "│ ");
                return;
            case Table table:
                foreach (var row in table.OfType<TableRow>())
                {
                    List<Cell> cells = Cell.ToCellList(prefix, Detail);
                    bool first = true;
                    foreach (var cell in row.OfType<TableCell>())
                    {
                        if (!first)
                            cells.AddRange(Cell.ToCellList("  │  ", Detail));
                        first = false;
                        foreach (var leaf in cell.OfType<LeafBlock>())
                            RenderInlines(cells, leaf.Inline, row.IsHeader ? Body with { Style = TextStyle.Bold } : Body);
                    }
                    lines.Add(cells);
                }
                break;
            case ThematicBreakBlock:
                Line(lines, prefix + "────", Detail);
                break;
            case LeafBlock { Inline: not null } leaf:
                var inlineCells = Cell.ToCellList(prefix, Detail);
                RenderInlines(inlineCells, leaf.Inline, leaf is HeadingBlock ? Body with { Style = TextStyle.Bold } : Body);
                lines.Add(inlineCells);
                break;
            default:
                return;
        }
        // Keep lists dense and give top-level paragraphs some breathing room.
        if (prefix.Length == 0)
            lines.Add([]);
    }

    private static void RenderInlines(List<Cell> cells, ContainerInline? container, Attribute style)
    {
        for (var inline = container?.FirstChild; inline != null; inline = inline.NextSibling)
        {
            switch (inline)
            {
                case LiteralInline literal: Add(literal.Content.ToString(), style); break;
                case HtmlEntityInline entity: Add(entity.Transcoded.ToString(), style); break;
                case LineBreakInline: Add(" ", style); break;
                case CodeInline code: Add(code.Content, Code); break;
                case AutolinkInline auto: Add(auto.Url, style with { Style = style.Style | TextStyle.Underline }); break;
                case LinkInline link:
                    RenderInlines(cells, link, style with { Style = style.Style | TextStyle.Underline });
                    if (!string.IsNullOrEmpty(link.Url))
                        Add($" ({link.Url})", Detail);
                    break;
                case EmphasisInline emphasis:
                    RenderInlines(cells, emphasis, style with
                    {
                        Style = style.Style | (emphasis.DelimiterCount == 2 ? TextStyle.Bold : TextStyle.Italic)
                    });
                    break;
                case ContainerInline nested: RenderInlines(cells, nested, style); break;
            }
        }

        // Entity decoding can introduce characters not present in the source.
        void Add(string text, Attribute attribute) => cells.AddRange(Cell.ToCellList(TerminalText.Safe(text, true), attribute));
    }

    private static void Line(List<List<Cell>> lines, string text, Attribute attribute)
        => lines.Add(Cell.ToCellList(TerminalText.Safe(text, true), attribute));
}