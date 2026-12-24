using System.Text;

namespace SLLM.Cli.Rendering;

internal static class TerminalText
{
    // Filter C0/C1 controls (including ESC, CSI, OSC, BEL and ST) independently
    // of chunk boundaries. Display CRLF as LF and never emit a raw carriage return.
    public static string Safe(string? text, bool singleLine = false)
    {
        if (string.IsNullOrEmpty(text))
            return "";

        var output = new StringBuilder(text.Length);
        foreach (var c in text)
        {
            if (c is '\n' or '\t')
                output.Append(singleLine ? ' ' : c);
            else if (!char.IsControl(c) && c is not ('\u202A' or '\u202B' or '\u202C'
                or '\u202D' or '\u202E' or '\u2066' or '\u2067' or '\u2068' or '\u2069'))
                output.Append(c);
        }

        return output.ToString();
    }
}