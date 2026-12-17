using SLLM.Core.Security.Sandbox;
using static SLLM.Core.Security.Sandbox.SandboxOutputStream;

namespace SLLM.Security.Tests;

public sealed class SandboxOutputQuotaTests
{
    [Fact]
    public void Append_BelowLimit_PreservesRawBytes()
    {
        using var quota = new SandboxOutputQuota(4);
        byte[] output = [0x00, 0xFF, 0x80];

        Assert.True(quota.Append(StandardOutput, output));

        Assert.False(quota.IsExceeded);
        Assert.Equal(3, quota.CapturedBytes);
        Assert.Equal(output, quota.GetStandardOutput());
        Assert.Empty(quota.GetStandardError());
    }

    [Fact]
    public void Append_ExactlyAtLimit_IsAccepted()
    {
        using var quota = new SandboxOutputQuota(3);

        Assert.True(quota.Append(StandardError, [1, 2, 3]));
        Assert.True(quota.Append(StandardOutput, []));

        Assert.False(quota.IsExceeded);
        Assert.Equal(quota.MaxBytes, quota.CapturedBytes);
        Assert.Equal(new byte[] { 1, 2, 3 }, quota.GetStandardError());
    }

    [Fact]
    public void Append_OneByteOverLimit_RetainsOnlyAllowedPrefix()
    {
        using var quota = new SandboxOutputQuota(3);

        Assert.False(quota.Append(StandardOutput, [1, 2, 3, 4]));

        Assert.True(quota.IsExceeded);
        Assert.Equal(3, quota.CapturedBytes);
        Assert.Equal(new byte[] { 1, 2, 3 }, quota.GetStandardOutput());
    }

    [Fact]
    public void Append_StandardOutputAndError_ShareOneBudget()
    {
        using var quota = new SandboxOutputQuota(4);

        Assert.True(quota.Append(StandardOutput, [1, 2]));
        Assert.True(quota.Append(StandardError, [3, 4]));
        Assert.False(quota.Append(StandardError, [5]));

        Assert.True(quota.IsExceeded);
        Assert.Equal(4, quota.CapturedBytes);
        Assert.Equal(new byte[] { 1, 2 }, quota.GetStandardOutput());
        Assert.Equal(new byte[] { 3, 4 }, quota.GetStandardError());
    }

    [Fact]
    public async Task Append_ConcurrentWriters_CannotExceedSharedBudget()
    {
        const int limit = 4097;
        const int writesPerStream = 128;
        using var quota = new SandboxOutputQuota(limit);
        var start = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        Task WriteAsync(SandboxOutputStream stream, byte value) => Task.Run(async () =>
        {
            byte[] chunk = new byte[64];
            Array.Fill(chunk, value);
            await start.Task;

            for (int index = 0; index < writesPerStream; index++)
                quota.Append(stream, chunk);
        });

        Task stdout = WriteAsync(StandardOutput, 0x11);
        Task stderr = WriteAsync(StandardError, 0x22);
        start.SetResult();
        await Task.WhenAll(stdout, stderr);

        byte[] capturedOutput = quota.GetStandardOutput();
        byte[] capturedError = quota.GetStandardError();
        Assert.True(quota.IsExceeded);
        Assert.Equal(limit, quota.CapturedBytes);
        Assert.Equal(limit, capturedOutput.Length + capturedError.Length);
        Assert.All(capturedOutput, value => Assert.Equal((byte)0x11, value));
        Assert.All(capturedError, value => Assert.Equal((byte)0x22, value));
    }

    [Fact]
    public void Append_AfterViolation_DoesNotAccumulateMoreOutput()
    {
        using var quota = new SandboxOutputQuota(2);
        Assert.False(quota.Append(StandardError, [1, 2, 3]));

        Assert.False(quota.Append(StandardOutput, [4]));
        Assert.False(quota.Append(StandardError, [5]));

        Assert.True(quota.IsExceeded);
        Assert.Equal(2, quota.CapturedBytes);
        Assert.Empty(quota.GetStandardOutput());
        Assert.Equal(new byte[] { 1, 2 }, quota.GetStandardError());
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void Constructor_NonPositiveLimit_IsRejected(int maxBytes)
    {
        Assert.Throws<ArgumentOutOfRangeException>(
            nameof(maxBytes), () => new SandboxOutputQuota(maxBytes));
    }
}