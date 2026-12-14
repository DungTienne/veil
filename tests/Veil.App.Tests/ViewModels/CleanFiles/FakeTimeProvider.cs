namespace Veil.App.Tests.ViewModels.CleanFiles;

/// <summary>A clock that only moves when the test says so (the Microsoft fake is not in the package list).</summary>
internal sealed class FakeTimeProvider : TimeProvider
{
    private long _timestamp;

    /// <inheritdoc />
    public override long TimestampFrequency => TimeSpan.TicksPerSecond;

    /// <inheritdoc />
    public override long GetTimestamp() => Interlocked.Read(ref _timestamp);

    /// <summary>Moves the clock forward.</summary>
    /// <param name="amount">How far to move it.</param>
    public void Advance(TimeSpan amount) => Interlocked.Add(ref _timestamp, amount.Ticks);
}
