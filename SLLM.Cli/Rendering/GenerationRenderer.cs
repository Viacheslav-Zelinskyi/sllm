using SLLM.Core.Models.Events;

namespace SLLM.Cli.Rendering;

public sealed class GenerationRenderer
{
    private readonly ConsoleRenderer _console;

    private readonly StreamingMarkdownBuffer _markdown;

    private GenerationRenderState _state;

    public GenerationRenderer(
        ConsoleRenderer console,
        StreamingMarkdownBuffer markdown)
    {
        _console = console;
        _markdown = markdown;
    }

    public void Begin()
    {
        _state = GenerationRenderState.None;

        _markdown.Begin();
    }

    public void Render(LlmEvent llmEvent)
    {
        switch (llmEvent)
        {
            case ReasoningDeltaEvent reasoning:

                RenderReasoning(TerminalText.Safe(reasoning.Text));

                break;

            case TextDeltaEvent text:

                RenderAnswer(TerminalText.Safe(text.Text));

                break;
        }
    }

    public void Complete()
    {
        if (_state != GenerationRenderState.None)
        {
            _markdown.Flush();
            Console.WriteLine();
        }

        _state = GenerationRenderState.None;
    }

    private void RenderReasoning(string text)
    {
        if (string.IsNullOrEmpty(text))
            return;

        if (_state != GenerationRenderState.Reasoning)
        {
            SwitchState(
                GenerationRenderState.Reasoning);

            _console.WriteColored(
                "Thinking...\n",
                ConsoleColor.DarkGray);
        }

        _markdown.Append(text);
    }

    private void RenderAnswer(string text)
    {
        if (string.IsNullOrEmpty(text))
            return;

        if (_state != GenerationRenderState.Answer)
        {
            SwitchState(
                GenerationRenderState.Answer);

            _console.WriteColored(
                "Assistant:\n",
                ConsoleColor.Green);
        }

        _markdown.Append(text);
    }

    private void SwitchState(
        GenerationRenderState state)
    {
        if (_state != GenerationRenderState.None)
        {
            _markdown.Flush();

            Console.WriteLine();
        }

        _state = state;

        _markdown.Begin(
            isReasoning:
                state == GenerationRenderState.Reasoning);
    }
}