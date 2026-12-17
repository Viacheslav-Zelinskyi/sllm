using System.Diagnostics;

namespace SLLM.Security.Tests.Helpers;

internal sealed class LeaseTestWorker : IAsyncDisposable
{
    private static readonly TimeSpan Timeout =
        TimeSpan.FromSeconds(15);

    private readonly Process _process;

    private readonly Task<string> _errorTask;

    private LeaseTestWorker(Process process)
    {
        _process = process;

        _errorTask =
            process.StandardError.ReadToEndAsync();
    }

    public static async Task<LeaseTestWorker> StartAsync(
        Guid workspaceId)
    {
        string workerPath = typeof(
            SLLM.Security.TestWorker.Program)
            .Assembly.Location;

        if (!File.Exists(workerPath))
        {
            throw new FileNotFoundException(
                "Test worker was not found.",
                workerPath);
        }

        string runtimeConfigPath =
            Path.ChangeExtension(
                workerPath,
                ".runtimeconfig.json");

        if (!File.Exists(runtimeConfigPath))
        {
            throw new FileNotFoundException(
                "Worker runtime configuration was not found.",
                runtimeConfigPath);
        }

        string dotnetHost =
            Environment.GetEnvironmentVariable(
                "DOTNET_HOST_PATH") ?? "dotnet";

        var startInfo = new ProcessStartInfo
        {
            FileName = dotnetHost,

            UseShellExecute = false,

            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,

            CreateNoWindow = true
        };

        startInfo.ArgumentList.Add(workerPath);
        startInfo.ArgumentList.Add("hold-lease");
        startInfo.ArgumentList.Add(workspaceId.ToString("D"));

        var process = Process.Start(startInfo)
            ?? throw new InvalidOperationException(
                "Failed to start test worker.");

        var worker = new LeaseTestWorker(process);

        try
        {
            string? response = await process
                .StandardOutput
                .ReadLineAsync()
                .WaitAsync(Timeout);

            if (response != "LEASE_ACQUIRED")
            {
                string error = process.HasExited
                    ? await worker._errorTask.WaitAsync(Timeout)
                    : "Worker returned an unexpected response.";

                throw new IOException(
                    $"Failed to acquire worker lease: {error}");
            }

            return worker;
        }
        catch
        {
            await worker.DisposeAsync();
            throw;
        }
    }

    public async Task ReleaseAsync()
    {
        await _process.StandardInput.WriteLineAsync(
            "release");

        await _process.StandardInput.FlushAsync();

        await _process
            .WaitForExitAsync()
            .WaitAsync(Timeout);

        if (_process.ExitCode != 0)
        {
            string error =
                await _errorTask.WaitAsync(Timeout);

            throw new IOException(
                $"Worker exited with code " +
                $"{_process.ExitCode}: {error}");
        }
    }

    public async Task KillAsync()
    {
        if (!_process.HasExited)
        {
            _process.Kill(entireProcessTree: true);
        }

        await _process
            .WaitForExitAsync()
            .WaitAsync(Timeout);
    }

    public async ValueTask DisposeAsync()
    {
        try
        {
            await KillAsync();
            await _errorTask.WaitAsync(Timeout);
        }
        finally
        {
            _process.Dispose();
        }
    }
}