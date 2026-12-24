namespace SLLM.Cli.Rendering;

internal interface ICommandDisplay
{
    CancellationToken CancellationToken { get; }
    void Write(string text);
    void ToolResult(string name, bool success);
    void Clear();
    string? Prompt(string label, string value = "", bool secret = false);
    string? PickFolder();
    bool Confirm(string label);
}