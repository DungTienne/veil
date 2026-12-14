namespace Veil.App.Tests.ViewModels.Export;

/// <summary>A clock that shows a time the test sets, in UTC, so the times the screens write are the same on every machine.</summary>
internal sealed class FixedClock(DateTimeOffset now) : TimeProvider
{
    /// <summary>Gets or sets the time the clock shows.</summary>
    public DateTimeOffset Now { get; set; } = now;

    /// <inheritdoc />
    public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;

    /// <inheritdoc />
    public override DateTimeOffset GetUtcNow() => Now;
}
