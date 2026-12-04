using SLLM.Core.Models;

namespace SLLM.Cli.Presentation;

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

    public void WriteAssistantHeader()
    {
        Console.ForegroundColor = ConsoleColor.Green;
        Console.Write("Assistant: ");
        Console.ResetColor();
    }

    public void WriteChunk(string chunk)
    {
        Console.Write(chunk);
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
}