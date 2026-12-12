using System.Diagnostics;

namespace SLLM.Cli.Rendering;

public sealed class GenerationSpinner : IAsyncDisposable
{
    private static readonly string[] Frames =
    [
        "⠋", "⠙", "⠹", "⠸", "⠼",
        "⠴", "⠦", "⠧", "⠇", "⠏"
    ];

    private readonly CancellationTokenSource _cts = new();

    private readonly Stopwatch _stopwatch =
        Stopwatch.StartNew();

    private readonly Task _animationTask;

    private readonly bool _enabled;

    private int _lastWidth;

    private bool _stopped;

    public GenerationSpinner()
    {
        _enabled =
            !Console.IsOutputRedirected &&
            Environment.GetEnvironmentVariable("TERM") != "dumb";

        _animationTask = _enabled
            ? AnimateAsync()
            : Task.CompletedTask;
    }

    private async Task AnimateAsync()
    {
        int frameIndex = 0;

        try
        {
            using var timer = new PeriodicTimer(
                TimeSpan.FromMilliseconds(80));

            do
            {
                double elapsed =
                    _stopwatch.Elapsed.TotalSeconds;

                string status = elapsed switch
                {
                    < 5 => "Waiting for model...",
                    < 15 => "Processing request...",
                    _ => "Still working..."
                };

                string frame =
                    Frames[frameIndex++ % Frames.Length];

                string text =
                    $"{frame} {status} {elapsed:F1}s";

                WriteFrame(text);
            }
            while (await timer.WaitForNextTickAsync(
                _cts.Token));
        }
        catch (OperationCanceledException)
            when (_cts.IsCancellationRequested)
        {
            // Normal spinner shutdown.
        }
    }

    private void WriteFrame(string text)
    {
        int width = Console.WindowWidth;

        if (width < 2)
            return;

        int maxWidth = width - 1;

        if (text.Length > maxWidth)
        {
            text = text[..maxWidth];
        }

        int paddingWidth = Math.Min(
            Math.Max(_lastWidth, text.Length),
            maxWidth);

        var previousColor = Console.ForegroundColor;

        try
        {
            Console.ForegroundColor =
                ConsoleColor.DarkCyan;

            Console.Write('\r');

            Console.Write(
                text.PadRight(paddingWidth));

            _lastWidth = text.Length;
        }
        finally
        {
            Console.ForegroundColor = previousColor;
        }
    }

    public async ValueTask StopAsync()
    {
        if (_stopped)
            return;

        _stopped = true;

        _cts.Cancel();

        await _animationTask;

        _stopwatch.Stop();

        if (_enabled && _lastWidth > 0)
        {
            int width = Math.Min(
                _lastWidth,
                Math.Max(0, Console.WindowWidth - 1));

            Console.Write('\r');
            Console.Write(new string(' ', width));
            Console.Write('\r');
        }
    }

    public async ValueTask DisposeAsync()
    {
        try
        {
            await StopAsync();
        }
        finally
        {
            _cts.Dispose();
        }
    }
}