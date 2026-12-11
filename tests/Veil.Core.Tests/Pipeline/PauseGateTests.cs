using Veil.Core.Pipeline;
using Xunit;

namespace Veil.Core.Tests.Pipeline;

public sealed class PauseGateTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public void NewGate_IsNotPausedAndWaitCompletesAtOnce()
    {
        var gate = new PauseGate();

        Assert.False(gate.IsPaused);
        Assert.True(gate.WaitAsync(Token).IsCompletedSuccessfully);
    }

    [Fact]
    public async Task WaitAsync_WhilePaused_StaysPendingUntilResumeAsync()
    {
        var gate = new PauseGate();
        gate.Pause();

        Task wait = gate.WaitAsync(Token);

        Assert.True(gate.IsPaused);
        Assert.False(wait.IsCompleted);

        gate.Resume();

        Assert.False(gate.IsPaused);
        await wait.WaitAsync(TimeSpan.FromSeconds(5), Token);
    }

    [Fact]
    public async Task Resume_ReleasesEveryWaiterAsync()
    {
        var gate = new PauseGate();
        gate.Pause();
        Task[] waiters = [gate.WaitAsync(Token), gate.WaitAsync(Token), gate.WaitAsync(Token)];

        gate.Resume();

        await Task.WhenAll(waiters).WaitAsync(TimeSpan.FromSeconds(5), Token);
    }

    [Fact]
    public async Task WaitAsync_CancelledWhilePaused_ThrowsAndKeepsTheGatePausedAsync()
    {
        var gate = new PauseGate();
        gate.Pause();
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(Token);

        Task wait = gate.WaitAsync(cts.Token);
        await cts.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => wait);
        Assert.True(gate.IsPaused);
        gate.Resume();
    }

    [Fact]
    public async Task Pause_CalledTwice_IsOneBarrierAndOneResumeReleasesItAsync()
    {
        var gate = new PauseGate();
        gate.Pause();
        Task wait = gate.WaitAsync(Token);
        gate.Pause();

        gate.Resume();

        await wait.WaitAsync(TimeSpan.FromSeconds(5), Token);
        Assert.False(gate.IsPaused);
    }

    [Fact]
    public void Resume_WhenNotPaused_DoesNothing()
    {
        var gate = new PauseGate();

        gate.Resume();

        Assert.False(gate.IsPaused);
        Assert.True(gate.WaitAsync(Token).IsCompletedSuccessfully);
    }

    [Fact]
    public async Task PauseAndResume_FromManyThreads_NeverLeaveAWaiterStuckAsync()
    {
        var gate = new PauseGate();
        using var stop = new CancellationTokenSource();
        Task flipper = Task.Run(
            async () =>
            {
                while (!stop.IsCancellationRequested)
                {
                    gate.Pause();
                    await Task.Yield();
                    gate.Resume();
                }
            },
            Token);

        Task[] workers = [.. Enumerable.Range(0, 4).Select(_ => Task.Run(
            async () =>
            {
                for (int i = 0; i < 2000; i++)
                {
                    await gate.WaitAsync(Token);
                }
            },
            Token))];

        // The flipper always ends on Resume, so waiting workers are released and every worker completes.
        await Task.WhenAll(workers).WaitAsync(TimeSpan.FromSeconds(30), Token);
        await stop.CancelAsync();
        await flipper;
        gate.Resume();
        Assert.False(gate.IsPaused);
    }
}
