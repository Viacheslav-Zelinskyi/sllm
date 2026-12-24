namespace SLLM.Cli.Application;

internal static class TerminalMode
{
    internal static bool UsePlain(string[] args)
    {
        if (args.Contains("--plain", StringComparer.OrdinalIgnoreCase) ||
            Console.IsInputRedirected || Console.IsOutputRedirected ||
            Console.IsErrorRedirected ||
            string.Equals(Environment.GetEnvironmentVariable("TERM"), "dumb", StringComparison.OrdinalIgnoreCase))
            return true;

        return !OperatingSystem.IsWindows() && string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("TERM"));
    }
}