namespace SLLM.Core.Security.Sandbox;

public sealed class SandboxCommand
{
    public string ExecutablePath { get; }

    public IReadOnlyList<string> Arguments { get; }

    public SandboxCommand(
        string executablePath,
        IEnumerable<string>? arguments = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(
            executablePath);

        if (!Path.IsPathFullyQualified(executablePath))
        {
            throw new ArgumentException(
                "Executable path must be absolute.",
                nameof(executablePath));
        }

        var items = arguments?.ToArray() ?? [];

        foreach (var argument in items)
        {
            ArgumentNullException.ThrowIfNull(argument);

            if (argument.Contains('\0'))
            {
                throw new ArgumentException(
                    "Arguments cannot contain null characters.",
                    nameof(arguments));
            }
        }

        ExecutablePath = Path.GetFullPath(executablePath);
        Arguments = Array.AsReadOnly(items);
    }
}