using SLLM.Core.Models;
using SLLM.Core.Models.Events;
using System.Text;

namespace SLLM.Cli.Rendering;

public class ConsoleRenderer
{
    public string? ReadPrompt()
    {
        Console.ForegroundColor = ConsoleColor.Cyan;
        Console.Write("\nYou: ");
        Console.ResetColor();

        return Console.ReadLine();
    }
    public void WriteChatMessage(ChatMessage message)
    {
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

        Console.WriteLine(message.Content);

        if (message.IsIncomplete)
        {
            WriteWarning("[Incomplete response]");
        }
    }

    public void WriteMessage(string message)
    {
        Console.WriteLine(message);
    }

    public void WriteError(string message)
    {
        Console.ForegroundColor = ConsoleColor.Red;
        Console.WriteLine(message);
        Console.ResetColor();
    }

    public void WriteWarning(string message)
    {
        Console.ForegroundColor = ConsoleColor.Yellow;
        Console.WriteLine(message);
        Console.ResetColor();
    }

    public void Clear()
    {
        Console.Clear();
    }

    public string ReadSecret(string prompt)
    {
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
        Console.Write($"{label} [{defaultValue}]: ");

        var value = Console.ReadLine();

        return string.IsNullOrWhiteSpace(value)
            ? defaultValue
            : value.Trim();
    }

    public void WriteUsage(UsageEvent usage)
    {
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