namespace SLLM.Core.Models;

public sealed record GenerationMetrics(
    TimeSpan? TimeToFirstToken,
    TimeSpan? TimeToFirstAnswer,
    TimeSpan TotalDuration,
    int? OutputTokens,
    int? ReasoningTokens)
{
    public int? AnswerTokens =>
        OutputTokens is { } output &&
        ReasoningTokens is { } reasoning &&
        reasoning >= 0 &&
        output >= reasoning
            ? output - reasoning
            : null;

    public TimeSpan? AnswerDuration =>
        TimeToFirstAnswer.HasValue
            ? TotalDuration - TimeToFirstAnswer.Value
            : null;

    public double? TokensPerSecond =>
        CalculateRate(OutputTokens, TotalDuration);

    public double? AnswerTokensPerSecond =>
        CalculateRate(AnswerTokens, AnswerDuration);

    private static double? CalculateRate(
        int? tokens,
        TimeSpan? duration)
    {
        if (tokens is not { } count ||
            duration is not { } time ||
            count < 0 ||
            time.TotalSeconds <= 0)
        {
            return null;
        }

        return count / time.TotalSeconds;
    }
}