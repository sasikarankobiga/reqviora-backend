using Reqviora.Infrastructure.Services;
using Xunit;

namespace Reqviora.Infrastructure.Tests;

public sealed class AiIdlePollingTests
{
    [Fact]
    public void Idle_backoff_is_bounded_and_resets_after_work()
    {
        var polling = new AiIdlePollBackoff(1000, 5000);
        Assert.Equal(TimeSpan.FromSeconds(1), polling.NextDelay());
        Assert.Equal(TimeSpan.FromSeconds(2), polling.NextDelay());
        Assert.Equal(TimeSpan.FromSeconds(4), polling.NextDelay());
        Assert.Equal(TimeSpan.FromSeconds(5), polling.NextDelay());
        Assert.Equal(TimeSpan.FromSeconds(5), polling.NextDelay());
        polling.Reset();
        Assert.Equal(TimeSpan.FromSeconds(1), polling.NextDelay());
    }

    [Theory]
    [InlineData(-1, -1, 100)]
    [InlineData(30000, 5000, 30000)]
    [InlineData(int.MaxValue, int.MaxValue, 30000)]
    public void Polling_settings_are_clamped(int minimum, int maximum, int expected)
    {
        var polling = new AiIdlePollBackoff(minimum, maximum);
        Assert.Equal(TimeSpan.FromMilliseconds(expected), polling.NextDelay());
        Assert.Equal(TimeSpan.FromMilliseconds(expected), polling.NextDelay());
    }

    [Fact]
    public async Task Enqueue_signal_is_coalesced_and_consumed_once()
    {
        var signal = new AiWorkerSignal();
        signal.NotifyWorkAvailable();
        signal.NotifyWorkAvailable();
        Assert.True(await signal.WaitForWorkAsync(TimeSpan.Zero, CancellationToken.None));
        Assert.False(await signal.WaitForWorkAsync(TimeSpan.Zero, CancellationToken.None));
        signal.NotifyWorkAvailable();
        Assert.True(await signal.WaitForWorkAsync(TimeSpan.Zero, CancellationToken.None));
    }

    [Fact]
    public async Task Idle_wait_honors_shutdown()
    {
        var signal = new AiWorkerSignal();
        using var cancellation = new CancellationTokenSource();
        var waiting = signal.WaitForWorkAsync(TimeSpan.FromSeconds(30), cancellation.Token);
        cancellation.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => { await waiting; });
    }
}
