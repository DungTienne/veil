using System.Runtime.InteropServices;
using Veil.App.Services;
using Xunit;

namespace Veil.App.Tests.Services;

/// <summary>The retry of a busy clipboard (CLIPBRD_E_CANT_OPEN surfaces as a COMException).</summary>
public sealed class ClipboardServiceTests
{
    private const int ClipboardCantOpen = unchecked((int)0x800401D0);

    // What Windows reports when another process has the clipboard open. The real exception type is the one the code under test catches.
#pragma warning disable CA2201
    private static COMException Busy() => new("busy", ClipboardCantOpen);
#pragma warning restore CA2201

    // A clock whose waits end at once, so the tests need no real delay.
    private sealed class InstantTimeProvider : TimeProvider
    {
        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period) =>
            base.CreateTimer(callback, state, TimeSpan.Zero, Timeout.InfiniteTimeSpan);
    }

    [Fact]
    public async Task Retry_BusyThenFree_ReturnsTheResultAsync()
    {
        int calls = 0;

        string result = await ClipboardService.RetryAsync(
            () => ++calls < 3 ? throw Busy() : Task.FromResult("ok"),
            maxAttempts: 5,
            TimeSpan.FromMilliseconds(100),
            new InstantTimeProvider());

        Assert.Equal("ok", result);
        Assert.Equal(3, calls);
    }

    [Fact]
    public async Task Retry_AlwaysBusy_ThrowsAfterTheLastAttemptAsync()
    {
        int calls = 0;

        await Assert.ThrowsAsync<COMException>(() => ClipboardService.RetryAsync<string>(
            () =>
            {
                calls++;
                throw Busy();
            },
            maxAttempts: 4,
            TimeSpan.FromMilliseconds(100),
            new InstantTimeProvider()));

        Assert.Equal(4, calls);
    }

    [Fact]
    public async Task Retry_OtherFailure_IsNotRepeatedAsync()
    {
        int calls = 0;

        await Assert.ThrowsAsync<InvalidOperationException>(() => ClipboardService.RetryAsync<string>(
            () =>
            {
                calls++;
                throw new InvalidOperationException("no");
            },
            maxAttempts: 5,
            TimeSpan.FromMilliseconds(100),
            new InstantTimeProvider()));

        Assert.Equal(1, calls);
    }

    [Fact]
    public async Task SetTextAsync_WithoutAWindow_DoesNothingAsync()
    {
        var service = new ClipboardService();

        await service.SetTextAsync("x");

        Assert.Null(await service.GetTextAsync());
    }
}
