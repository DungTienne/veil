using Veil.App.ViewModels;
using Xunit;

namespace Veil.App.Tests.ViewModels.CleanFiles;

/// <summary>The progress fraction, the running time without pauses, and the rounded "time left" text.</summary>
public sealed class ScanEstimateTests
{
    private readonly FakeTimeProvider _clock = new();

    private ScanEstimate NewEstimate()
    {
        var estimate = new ScanEstimate(_clock);
        estimate.Start();
        return estimate;
    }

    [Fact]
    public void Fraction_FilesDoneAndSheetsInProgress_AreAddedUp()
    {
        double fraction = ScanEstimate.Fraction(filesDone: 2, totalFiles: 6, inProgress: [0.5, 0.25, 0]);

        Assert.Equal(2.75 / 6, fraction, precision: 10);
    }

    [Theory]
    [InlineData(0, 0, 0)]
    [InlineData(0, 4, 0)]
    [InlineData(4, 4, 1)]
    public void Fraction_Edges(int done, int total, double expected) =>
        Assert.Equal(expected, ScanEstimate.Fraction(done, total, []));

    [Fact]
    public void Fraction_OutOfRangeInput_IsClamped()
    {
        Assert.Equal(1, ScanEstimate.Fraction(3, 2, [2.0]));
        Assert.Equal(0.5, ScanEstimate.Fraction(0, 2, [1.0, -3.0]));
    }

    [Fact]
    public void Fraction_NullInProgress_Throws() =>
        Assert.Throws<ArgumentNullException>(() => ScanEstimate.Fraction(0, 1, null!));

    [Fact]
    public void New_Clock_IsNotRunningAndNothingElapsed()
    {
        var estimate = new ScanEstimate(_clock);

        Assert.False(estimate.IsRunning);
        Assert.Equal(TimeSpan.Zero, estimate.Elapsed);
    }

    [Fact]
    public void New_NullClock_Throws() => Assert.Throws<ArgumentNullException>(() => new ScanEstimate(null!));

    [Fact]
    public void Elapsed_PausedIntervals_AreLeftOut()
    {
        ScanEstimate estimate = NewEstimate();
        _clock.Advance(TimeSpan.FromSeconds(4));
        estimate.Pause();
        Assert.False(estimate.IsRunning);
        _clock.Advance(TimeSpan.FromSeconds(100));
        estimate.Pause();
        estimate.Resume();
        Assert.True(estimate.IsRunning);
        estimate.Resume();
        _clock.Advance(TimeSpan.FromSeconds(3));

        Assert.Equal(TimeSpan.FromSeconds(7), estimate.Elapsed);

        estimate.Stop();
        _clock.Advance(TimeSpan.FromSeconds(50));

        Assert.Equal(TimeSpan.FromSeconds(7), estimate.Elapsed);
    }

    [Fact]
    public void Start_Again_ResetsTheRunningTime()
    {
        ScanEstimate estimate = NewEstimate();
        _clock.Advance(TimeSpan.FromSeconds(30));

        estimate.Start();

        Assert.Equal(TimeSpan.Zero, estimate.Elapsed);
    }

    [Fact]
    public void GetRemaining_BeforeFiveSeconds_IsHidden()
    {
        ScanEstimate estimate = NewEstimate();
        _clock.Advance(TimeSpan.FromSeconds(4.9));

        Assert.Null(estimate.GetRemaining(filesDone: 1, fraction: 0.5));
        Assert.Null(estimate.GetRemainingText(1, 0.5));
    }

    [Fact]
    public void GetRemaining_NoFileDoneYet_IsHidden()
    {
        ScanEstimate estimate = NewEstimate();
        _clock.Advance(TimeSpan.FromSeconds(60));

        Assert.Null(estimate.GetRemaining(filesDone: 0, fraction: 0.4));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public void GetRemaining_NothingOrEverythingDone_IsHidden(double fraction)
    {
        ScanEstimate estimate = NewEstimate();
        _clock.Advance(TimeSpan.FromSeconds(60));

        Assert.Null(estimate.GetRemaining(filesDone: 1, fraction));
    }

    [Fact]
    public void GetRemaining_AtFiveSeconds_UsesTheStraightLine()
    {
        ScanEstimate estimate = NewEstimate();
        _clock.Advance(TimeSpan.FromSeconds(5));

        TimeSpan? remaining = estimate.GetRemaining(filesDone: 1, fraction: 0.25);

        Assert.Equal(TimeSpan.FromSeconds(15), remaining);
        Assert.Equal("Còn khoảng 15 giây", estimate.GetRemainingText(1, 0.25));
    }

    [Fact]
    public void GetRemaining_WhilePaused_DoesNotShrinkWithTheClock()
    {
        ScanEstimate estimate = NewEstimate();
        _clock.Advance(TimeSpan.FromSeconds(10));
        estimate.Pause();
        _clock.Advance(TimeSpan.FromSeconds(500));

        Assert.Equal("Còn khoảng 10 giây", estimate.GetRemainingText(1, 0.5));
    }

    [Theory]
    [InlineData(0.2, 5)]
    [InlineData(1, 5)]
    [InlineData(5, 5)]
    [InlineData(5.1, 10)]
    [InlineData(24, 25)]
    [InlineData(25, 25)]
    [InlineData(25.5, 30)]
    [InlineData(55, 55)]
    public void FormatRemaining_UnderAMinute_RoundsUpToFiveSeconds(double seconds, int expected) =>
        Assert.Equal($"Còn khoảng {expected} giây", ScanEstimate.FormatRemaining(TimeSpan.FromSeconds(seconds)));

    [Theory]
    [InlineData(55.1)]
    [InlineData(59.9)]
    [InlineData(60)]
    [InlineData(89)]
    public void FormatRemaining_AroundAMinute_SaysOneMinute(double seconds) =>
        Assert.Equal("Còn khoảng 1 phút", ScanEstimate.FormatRemaining(TimeSpan.FromSeconds(seconds)));

    [Theory]
    [InlineData(90, 2)]
    [InlineData(119, 2)]
    [InlineData(149, 2)]
    [InlineData(150, 3)]
    [InlineData(3600, 60)]
    public void FormatRemaining_FromAMinute_RoundsToWholeMinutes(double seconds, int expected) =>
        Assert.Equal($"Còn khoảng {expected} phút", ScanEstimate.FormatRemaining(TimeSpan.FromSeconds(seconds)));

    [Fact]
    public void FormatRemaining_Negative_IsTheShortestWording() =>
        Assert.Equal("Còn khoảng 5 giây", ScanEstimate.FormatRemaining(TimeSpan.FromSeconds(-3)));
}
