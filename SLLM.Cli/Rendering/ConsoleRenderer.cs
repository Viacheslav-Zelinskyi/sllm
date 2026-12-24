using SLLM.Core.Models;
using SLLM.Core.Models.Events;
using System.Text;

namespace SLLM.Cli.Rendering;

public class ConsoleRenderer
{
    internal ICommandDisplay? Display { get; set; }
    internal CancellationToken CommandCancellation => Display?.CancellationToken ?? CancellationToken.None;

    internal string? Prompt(string label)
    {
        if (Display is { } display)
            return display.Prompt(label);

        Console.Write(TerminalText.Safe(label));
        return Console.ReadLine();
    }

    internal bool Confirm(string label)
    {
        if (Display is { } display)
            return display.Confirm(label);

        return string.Equals(Prompt($"{label} [y/N]: ")?.Trim(), "y",
            StringComparison.OrdinalIgnoreCase);
    }

    public string? ReadPrompt()
    {
        Console.ForegroundColor = ConsoleColor.Cyan;
        Console.Write("\nYou: ");
        Console.ResetColor();

        return Console.ReadLine();
    }
    public void WriteChatMessage(ChatMessage message)
    {
        // The TUI loads persisted messages directly rather than duplicating /resume output.
        if (Display != null)
            return;

        Console.ForegroundColor = message.Role switch
        {
            MessageRole.User => ConsoleColor.Cyan,
            MessageRole.Assistant => ConsoleColor.Green,
            MessageRole.System => ConsoleColor.DarkGray,
            MessageRole.Tool => ConsoleColor.Magenta,
            _ => ConsoleColor.White
        };

        Console.Write($"{message.Role}: ");
        Console.ResetColor();

        Console.WriteLine(TerminalText.Safe(message.Content));

        if (message.IsIncomplete)
        {
            WriteWarning("[Incomplete response]");
        }
    }

    public void WriteMessage(string message)
    {
        message = TerminalText.Safe(message);
        if (Display is { } display)
            display.Write(message);
        else
            Console.WriteLine(message);
    }

    public void WriteError(string message)
    {
        message = TerminalText.Safe(message);
        if (Display is { } display)
        {
            display.Write($"Error: {message}");
            return;
        }

        Console.ForegroundColor = ConsoleColor.Red;
        Console.WriteLine(message);
        Console.ResetColor();
    }

    public void WriteWarning(string message)
    {
        message = TerminalText.Safe(message);
        if (Display is { } display)
        {
            display.Write($"Warning: {message}");
            return;
        }

        Console.ForegroundColor = ConsoleColor.Yellow;
        Console.WriteLine(message);
        Console.ResetColor();
    }

    public void Clear()
    {
        if (Display is { } display)
            display.Clear();
        else if (!Console.IsOutputRedirected)
            Console.Clear();
    }

    public string ReadSecret(string prompt)
    {
        if (Display is { } display)
            return display.Prompt(prompt, secret: true) ?? throw new OperationCanceledException();

        if (Console.IsInputRedirected)
        {
            throw new InvalidOperationException(
                "Interactive input is required.");
        }

        Console.Write(prompt);

        var secret = new StringBuilder();

        while (true)
        {
            var key = Console.ReadKey(intercept: true);

            if (key.Key == ConsoleKey.Enter)
            {
                break;
            }

            if (key.Key == ConsoleKey.Backspace)
            {
                if (secret.Length > 0)
                {
                    secret.Length--;
                    Console.Write("\b \b");
                }

                continue;
            }

            if (!char.IsControl(key.KeyChar))
            {
                secret.Append(key.KeyChar);
                Console.Write("*");
            }
        }

        Console.WriteLine();

        return secret.ToString();
    }

    public string ReadValue(
    string label,
    string defaultValue = "")
    {
        if (Display is { } display)
        {
            var answer = display.Prompt(label, defaultValue) ?? throw new OperationCanceledException();
            return string.IsNullOrWhiteSpace(answer) ? defaultValue : answer.Trim();
        }

        Console.Write($"{label} [{defaultValue}]: ");

        var value = Console.ReadLine();

        return string.IsNullOrWhiteSpace(value)
            ? defaultValue
            : value.Trim();
    }

    public void WriteUsage(UsageEvent usage)
    {
        if (Display != null)
        {
            WriteMessage($"Tokens · input {usage.InputTokens} · output {usage.OutputTokens} · reasoning {usage.ReasoningTokens} · cached {usage.CachedInputTokens}");
            return;
        }
        var previousColor = Console.ForegroundColor;

        try
        {
            Console.ForegroundColor = ConsoleColor.DarkGray;

            Console.WriteLine();

            Console.WriteLine(
                $"Input: {usage.InputTokens?.ToString() ?? "N/A"} | " +
                $"Output: {usage.OutputTokens?.ToString() ?? "N/A"} | " +
                $"Reasoning: {usage.ReasoningTokens?.ToString() ?? "N/A"} | " +
                $"Cached: {usage.CachedInputTokens?.ToString() ?? "N/A"}");
        }
        finally
        {
            Console.ForegroundColor = previousColor;
        }
    }

    public void WriteColored(
        string text,
        ConsoleColor color)
    {
        text = TerminalText.Safe(text);
        if (Display != null)
        {
            WriteMessage(text);
            return;
        }

        var previousColor = Console.ForegroundColor;

        try
        {
            Console.ForegroundColor = color;
            Console.Write(text);
        }
        finally
        {
            Console.ForegroundColor = previousColor;
        }
    }

    public void WriteMetrics(GenerationMetrics metrics)
    {
        static string FormatTime(TimeSpan? time)
        {
            return time.HasValue
                ? $"{time.Value.TotalSeconds:F2}s"
                : "N/A";
        }

        static string FormatRate(double? rate)
        {
            return rate.HasValue
                ? $"{rate.Value:F2} tok/s"
                : "N/A";
        }

        WriteColored(
            $"TTFT: {FormatTime(metrics.TimeToFirstToken)} | " +
            $"TTFA: {FormatTime(metrics.TimeToFirstAnswer)} | " +
            $"Total: {FormatTime(metrics.TotalDuration)}\n" +
            $"Effective: {FormatRate(metrics.TokensPerSecond)} | " +
            $"Answer: {FormatRate(metrics.AnswerTokensPerSecond)}\n",
            ConsoleColor.DarkGray);
    }
}