using System.Text;

namespace SLLM.Cli.Rendering;

public sealed class StreamingMarkdownBuffer
{
    private readonly MarkdownRenderer _renderer;

    private readonly StringBuilder _buffer = new();
    private readonly StringBuilder _line = new();

    private bool _isReasoning;
    private bool _insideFence;
    private bool _insideList;

    private char _fenceCharacter;
    private int _fenceLength;

    public StreamingMarkdownBuffer(
        MarkdownRenderer renderer)
    {
        _renderer = renderer;
    }

    public void Begin(bool isReasoning = false)
    {
        _buffer.Clear();
        _line.Clear();

        _isReasoning = isReasoning;
        _insideFence = false;
        _insideList = false;

        _fenceCharacter = '\0';
        _fenceLength = 0;
    }

    public void Append(string text)
    {
        foreach (char character in text)
        {
            if (character == '\r')
                continue;

            if (character == '\n')
            {
                ProcessLine(_line.ToString());

                _line.Clear();
            }
            else
            {
                _line.Append(character);
            }
        }
    }

    public void Flush()
    {
        if (_line.Length > 0)
        {
            _buffer.Append(_line);
            _line.Clear();
        }

        RenderBuffer();
    }

    private void ProcessLine(string line)
    {
        string trimmed = line.TrimStart();

        if (_insideFence)
        {
            _buffer.AppendLine(line);

            if (IsClosingFence(trimmed))
            {
                _insideFence = false;

                if (!_insideList)
                    RenderBuffer();
            }

            return;
        }

        if (TryGetFence(
                trimmed,
                out char character,
                out int length))
        {
            _insideFence = true;

            _fenceCharacter = character;
            _fenceLength = length;

            _buffer.AppendLine(line);

            return;
        }

        if (IsListItem(trimmed))
        {
            _insideList = true;
        }

        if (_insideList &&
            !string.IsNullOrWhiteSpace(line) &&
            !char.IsWhiteSpace(line[0]) &&
            !IsListItem(trimmed))
        {
            if (_buffer.Length > 0 &&
                EndsWithBlankLine())
            {
                RenderBuffer();

                _insideList = false;
            }
        }

        _buffer.AppendLine(line);

        if (string.IsNullOrWhiteSpace(line) &&
            !_insideList)
        {
            RenderBuffer();
        }
    }

    private void RenderBuffer()
    {
        if (_buffer.Length == 0)
            return;

        _renderer.Render(
            _buffer.ToString(),
            _isReasoning);

        _buffer.Clear();
    }

    private bool IsClosingFence(string line)
    {
        if (!TryGetFence(
                line,
                out char character,
                out int length))
        {
            return false;
        }

        return character == _fenceCharacter &&
               length >= _fenceLength &&
               string.IsNullOrWhiteSpace(line[length..]);
    }

    private static bool TryGetFence(
        string line,
        out char character,
        out int length)
    {
        character = '\0';
        length = 0;

        if (line.Length < 3)
            return false;

        if (line[0] is not ('`' or '~'))
            return false;

        character = line[0];

        while (length < line.Length &&
               line[length] == character)
        {
            length++;
        }

        return length >= 3;
    }

    private static bool IsListItem(string line)
    {
        if (line.Length < 2)
            return false;

        if (line.StartsWith("- ") ||
            line.StartsWith("* ") ||
            line.StartsWith("+ "))
        {
            return true;
        }

        int index = 0;

        while (index < line.Length &&
               char.IsAsciiDigit(line[index]))
        {
            index++;
        }

        return index > 0 &&
               index + 1 < line.Length &&
               line[index] is '.' or ')' &&
               char.IsWhiteSpace(line[index + 1]);
    }

    private bool EndsWithBlankLine()
    {
        return _buffer.ToString()
            .EndsWith(
                Environment.NewLine +
                Environment.NewLine,
                StringComparison.Ordinal);
    }
}