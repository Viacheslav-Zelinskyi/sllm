namespace SLLM.Core.Security.Sandbox;

internal sealed class SandboxOutputQuota : IDisposable
{
    private readonly object _sync = new();
    private readonly MemoryStream _stdout = new();
    private readonly MemoryStream _stderr = new();
    private int _capturedBytes;
    private bool _isExceeded;
    private bool _disposed;

    public SandboxOutputQuota(int maxBytes)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxBytes);
        MaxBytes = maxBytes;
    }

    public int MaxBytes { get; }

    public int CapturedBytes
    {
        get
        {
            lock (_sync)
                return _capturedBytes;
        }
    }

    public bool IsExceeded
    {
        get
        {
            lock (_sync)
                return _isExceeded;
        }
    }

    public bool Append(SandboxOutputStream stream, ReadOnlySpan<byte> data)
    {
        lock (_sync)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);

            var destination = stream switch
            {
                SandboxOutputStream.StandardOutput => _stdout,
                SandboxOutputStream.StandardError => _stderr,
                _ => throw new ArgumentOutOfRangeException(nameof(stream))
            };

            if (_isExceeded)
                return false;

            int accepted = Math.Min(MaxBytes - _capturedBytes, data.Length);
            if (accepted > 0)
            {
                destination.Write(data[..accepted]);
                _capturedBytes += accepted;
            }

            _isExceeded = accepted < data.Length;
            return !_isExceeded;
        }
    }

    public byte[] GetStandardOutput() => CopyOutput(_stdout);

    public byte[] GetStandardError() => CopyOutput(_stderr);

    private byte[] CopyOutput(MemoryStream stream)
    {
        lock (_sync)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            return stream.ToArray();
        }
    }

    public void Dispose()
    {
        lock (_sync)
        {
            if (_disposed)
                return;

            _disposed = true;
            _stdout.Dispose();
            _stderr.Dispose();
        }
    }
}