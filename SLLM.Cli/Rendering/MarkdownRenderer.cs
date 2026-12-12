using Markdig;
using Markdig.Extensions.Tables;
using Markdig.Syntax;
using Markdig.Syntax.Inlines;
using System.Text;

namespace SLLM.Cli.Rendering;

public sealed class MarkdownRenderer
{
    private const string Reset = "\x1b[0m";
    private const string Bold = "\x1b[1m";
    private const string Italic = "\x1b[3m";
    private const string Underline = "\x1b[4m";

    private const string Gray = "\x1b[90m";
    private const string Cyan = "\x1b[96m";
    private const string Yellow = "\x1b[93m";
    private const string Green = "\x1b[92m";

    private readonly MarkdownPipeline _pipeline =
        new MarkdownPipelineBuilder()
            .UsePipeTables()
            .DisableHtml()
            .Build();

    private readonly bool _useAnsi =
        !Console.IsOutputRedirected &&
        Environment.GetEnvironmentVariable("NO_COLOR") == null;

    public void Render(
        string markdown,
        bool isReasoning = false)
    {
        if (string.IsNullOrWhiteSpace(markdown))
            return;

        var document = Markdown.Parse(
            Sanitize(markdown), _pipeline);

        var style = isReasoning ? Gray : "";

        foreach (var block in document)
        {
            RenderBlock(block, 0, style);
        }

        WriteStyle(Reset);
    }

    private void RenderBlock(
        Block block,
        int indent,
        string style)
    {
        string padding = new(' ', indent);

        switch (block)
        {
            case HeadingBlock heading:

                Console.Write(padding);

                RenderInlines(
                    heading.Inline,
                    style + Bold + Underline);

                Console.WriteLine();
                Console.WriteLine();

                break;

            case ParagraphBlock paragraph:

                Console.Write(padding);

                RenderInlines(
                    paragraph.Inline,
                    style);

                Console.WriteLine();
                Console.WriteLine();

                break;

            case FencedCodeBlock fencedCode:

                RenderCode(
                    fencedCode,
                    fencedCode.Info ?? "",
                    indent,
                    style);

                break;

            case CodeBlock code:

                RenderCode(code, "", indent, style);

                break;

            case ListBlock list:

                RenderList(list, indent, style);

                break;

            case QuoteBlock quote:

                Console.Write(padding);

                WriteStyled("│ Quote", style + Gray);

                Console.WriteLine();

                foreach (var child in quote)
                {
                    RenderBlock(child, indent + 2, style + Gray);
                }

                break;

            case ThematicBreakBlock:

                Console.Write(padding);

                WriteStyled(
                    new string('─', 40),
                    style + Gray);

                Console.WriteLine();
                Console.WriteLine();

                break;

            case Table table:

                RenderTable(table, indent, style);

                break;

            case ContainerBlock container:

                foreach (var child in container)
                {
                    RenderBlock(child, indent, style);
                }

                break;

            case LeafBlock leaf:

                Console.Write(padding);

                if (leaf.Inline != null)
                    RenderInlines(leaf.Inline, style);
                else
                    WriteStyled(leaf.Lines.ToString(), style);

                Console.WriteLine();

                break;
        }
    }

    private void RenderInlines(
        ContainerInline? container,
        string style)
    {
        if (container == null)
            return;

        var child = container.FirstChild;

        while (child != null)
        {
            RenderInline(child, style);
            child = child.NextSibling;
        }
    }

    private void RenderInline(
        Inline inline,
        string style)
    {
        switch (inline)
        {
            case LiteralInline literal:

                WriteStyled(
                    literal.Content.ToString(),
                    style);

                break;

            case EmphasisInline emphasis:

                string emphasisStyle =
                    emphasis.DelimiterCount == 2
                        ? Bold
                        : Italic;

                RenderInlines(
                    emphasis,
                    style + emphasisStyle);

                break;

            case CodeInline code:

                WriteStyled(
                    code.Content,
                    style + Yellow);

                break;

            case LinkInline link:

                RenderInlines(
                    link,
                    style + Cyan + Underline);

                if (!string.IsNullOrEmpty(link.Url))
                {
                    WriteStyled(
                        $" ({link.Url})",
                        style + Gray);
                }

                break;

            case AutolinkInline autoLink:

                WriteStyled(
                    autoLink.Url,
                    style + Cyan + Underline);

                break;

            case HtmlEntityInline entity:

                WriteStyled(
                    entity.Transcoded.ToString(),
                    style);

                break;

            case LineBreakInline:

                Console.WriteLine();

                break;

            case ContainerInline container:

                RenderInlines(container, style);

                break;
        }
    }

    private void RenderCode(
        CodeBlock block,
        string language,
        int indent,
        string style)
    {
        string padding = new(' ', indent);

        Console.Write(padding);

        WriteStyled(
            $"┌─ {(string.IsNullOrWhiteSpace(language)
                ? "Code"
                : language)}",
            style + Gray);

        Console.WriteLine();

        string code = block.Lines.ToString();

        foreach (string line in code.Split('\n'))
        {
            Console.Write(padding);

            WriteStyled("│ ", style + Gray);
            WriteStyled(line, style + Green);

            Console.WriteLine();
        }

        Console.Write(padding);

        WriteStyled(
            "└────────────────────────────────",
            style + Gray);

        Console.WriteLine();
        Console.WriteLine();
    }

    private void RenderList(
        ListBlock list,
        int indent,
        string style)
    {
        int number = int.TryParse(
            list.OrderedStart,
            out int start)
                ? start
                : 1;

        foreach (var block in list)
        {
            if (block is not ListItemBlock item)
                continue;

            string marker = list.IsOrdered
                ? $"{number++}. "
                : "• ";

            Console.Write(new string(' ', indent));

            WriteStyled(marker, style + Cyan);

            bool first = true;

            foreach (var child in item)
            {
                if (child is ParagraphBlock paragraph)
                {
                    if (!first)
                    {
                        Console.Write(
                            new string(' ',
                                indent + marker.Length));
                    }

                    RenderInlines(
                        paragraph.Inline, style);

                    Console.WriteLine();
                }
                else
                {
                    if (first)
                        Console.WriteLine();

                    RenderBlock(
                        child,
                        indent + marker.Length,
                        style);
                }

                first = false;
            }

            if (first)
                Console.WriteLine();
        }

        Console.WriteLine();
    }

    private void RenderTable(
        Table table,
        int indent,
        string style)
    {
        var rows = new List<string[]>();

        foreach (var block in table)
        {
            if (block is not TableRow row)
                continue;

            var cells = new List<string>();

            foreach (var cellBlock in row)
            {
                if (cellBlock is TableCell cell)
                {
                    cells.Add(
                        GetPlainText(cell)
                            .Replace('\n', ' ')
                            .Trim());
                }
            }

            rows.Add(cells.ToArray());
        }

        if (rows.Count == 0)
            return;

        int columns = rows.Max(row => row.Length);

        if (columns == 0)
            return;

        var widths = new int[columns];

        foreach (var row in rows)
        {
            for (int i = 0; i < row.Length; i++)
            {
                widths[i] = Math.Max(
                    widths[i], row[i].Length);
            }
        }

        string padding = new(' ', indent);

        void Border(
            char left,
            char middle,
            char right)
        {
            Console.Write(padding);

            string border = left +
                string.Join(
                    middle.ToString(),
                    widths.Select(width =>
                        new string('─', width + 2))) +
                right;

            WriteStyled(border, style + Gray);

            Console.WriteLine();
        }

        Border('┌', '┬', '┐');

        for (int rowIndex = 0;
             rowIndex < rows.Count;
             rowIndex++)
        {
            Console.Write(padding);

            WriteStyled("│", style + Gray);

            var row = rows[rowIndex];

            for (int col = 0; col < columns; col++)
            {
                string value = col < row.Length
                    ? row[col]
                    : "";

                string cellStyle = rowIndex == 0
                    ? style + Bold
                    : style;

                WriteStyled(
                    $" {value.PadRight(widths[col])} ",
                    cellStyle);

                WriteStyled("│", style + Gray);
            }

            Console.WriteLine();

            if (rowIndex == 0 && rows.Count > 1)
                Border('├', '┼', '┤');
        }

        Border('└', '┴', '┘');

        Console.WriteLine();
    }

    private static string GetPlainText(Block block)
    {
        var builder = new StringBuilder();

        if (block is LeafBlock leaf &&
            leaf.Inline != null)
        {
            AppendPlainText(leaf.Inline, builder);
        }
        else if (block is ContainerBlock container)
        {
            foreach (var child in container)
            {
                builder.Append(GetPlainText(child));
                builder.Append(' ');
            }
        }

        return builder.ToString().Trim();
    }

    private static void AppendPlainText(
        Inline inline,
        StringBuilder builder)
    {
        switch (inline)
        {
            case LiteralInline literal:
                builder.Append(literal.Content.ToString());
                break;

            case CodeInline code:
                builder.Append(code.Content);
                break;

            case HtmlEntityInline entity:
                builder.Append(entity.Transcoded.ToString());
                break;

            case AutolinkInline link:
                builder.Append(link.Url);
                break;

            case LineBreakInline:
                builder.Append(' ');
                break;

            case ContainerInline container:

                var child = container.FirstChild;

                while (child != null)
                {
                    AppendPlainText(child, builder);
                    child = child.NextSibling;
                }

                break;
        }
    }

    private void WriteStyled(
        string text,
        string style)
    {
        WriteStyle(style);

        Console.Write(Sanitize(text));

        WriteStyle(Reset);
    }

    private void WriteStyle(string style)
    {
        if (_useAnsi)
            Console.Write(style);
    }

    private static string Sanitize(string text)
    {
        var builder = new StringBuilder(text.Length);

        foreach (char character in text)
        {
            if (character is '\n' or '\t')
            {
                builder.Append(character);
                continue;
            }

            if (!char.IsControl(character))
            {
                builder.Append(character);
            }
        }

        return builder.ToString();
    }
}