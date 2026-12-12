using SLLM.Core.Models;
using SLLM.Core.Models.Events;
using System.Diagnostics;

namespace SLLM.Core.Services;

public sealed class GenerationTimer
{
    private readonly Stopwatch _stopwatch =
        Stopwatch.StartNew();

    private TimeSpan? _firstToken;
    private TimeSpan? _firstAnswer;

    private int? _outputTokens;
    private int? _reasoningTokens;

    public void Observe(LlmEvent llmEvent)
    {
        switch (llmEvent)
        {
            case ReasoningDeltaEvent reasoning
                when !string.IsNullOrEmpty(reasoning.Text):

                _firstToken ??= _stopwatch.Elapsed;

                break;

            case TextDeltaEvent text
                when !string.IsNullOrEmpty(text.Text):

                _firstToken ??= _stopwatch.Elapsed;
                _firstAnswer ??= _stopwatch.Elapsed;

                break;

            case UsageEvent usage:

                _outputTokens =
                    usage.OutputTokens ?? _outputTokens;

                _reasoningTokens =
                    usage.ReasoningTokens ?? _reasoningTokens;

                break;
        }
    }

    public GenerationMetrics Complete()
    {
        _stopwatch.Stop();

        return new GenerationMetrics(
            TimeToFirstToken: _firstToken,
            TimeToFirstAnswer: _firstAnswer,
            TotalDuration: _stopwatch.Elapsed,
            OutputTokens: _outputTokens,
            ReasoningTokens: _reasoningTokens);
    }
}