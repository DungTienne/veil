using System.Globalization;
using System.Text;
using Veil.App.Resources;

namespace Veil.App.ViewModels;

/// <summary>
/// Estimates how much of a batch scan is done and how long it will still take. Only time the scan really ran counts:
/// paused intervals are left out. Pure logic on a <see cref="TimeProvider"/>, so tests can drive the clock.
/// </summary>
/// <remarks>
/// The estimate is a straight line: remaining = running time × (1 - f) / f, where f is the fraction done. It is only
/// shown once it can be trusted (at least one file finished and the scan ran for a few seconds), and it is rounded
/// because an exact number would pretend to be more precise than it is.
/// </remarks>
internal sealed class ScanEstimate(TimeProvider clock)
{
    /// <summary>How long the scan must have run before a remaining time is shown.</summary>
    public static readonly TimeSpan MinimumRunningTime = TimeSpan.FromSeconds(5);

    private const int SecondsStep = 5;
    private const int SecondsPerMinute = 60;

    // Parsed once: the strings come from resources, which do not change while the app runs.
    private static readonly CompositeFormat _secondsFormat = CompositeFormat.Parse(Strings.CleanFiles_Remaining_Seconds_Format);
    private static readonly CompositeFormat _minutesFormat = CompositeFormat.Parse(Strings.CleanFiles_Remaining_Minutes_Format);

    private readonly TimeProvider _clock = clock ?? throw new ArgumentNullException(nameof(clock));

    // Running time collected from finished stretches; the stretch in progress starts at _stretchStart.
    private TimeSpan _accumulated;
    private long? _stretchStart;

    /// <summary>Gets a value indicating whether the clock is running (started and not paused or stopped).</summary>
    public bool IsRunning => _stretchStart is not null;

    /// <summary>Gets the running time so far, without the paused intervals.</summary>
    public TimeSpan Elapsed => _stretchStart is { } start ? _accumulated + _clock.GetElapsedTime(start) : _accumulated;

    /// <summary>Starts a new scan: the running time begins at zero.</summary>
    public void Start()
    {
        _accumulated = TimeSpan.Zero;
        _stretchStart = _clock.GetTimestamp();
    }

    /// <summary>Stops counting time until <see cref="Resume"/>. Does nothing when not running.</summary>
    public void Pause()
    {
        if (_stretchStart is { } start)
        {
            _accumulated += _clock.GetElapsedTime(start);
            _stretchStart = null;
        }
    }

    /// <summary>Counts time again after <see cref="Pause"/>. Does nothing when already running.</summary>
    public void Resume() => _stretchStart ??= _clock.GetTimestamp();

    /// <summary>Freezes the running time at the end of the scan.</summary>
    public void Stop() => Pause();

    /// <summary>Calculates the fraction of the batch that is done.</summary>
    /// <param name="filesDone">Files that are finished.</param>
    /// <param name="totalFiles">Files in the batch.</param>
    /// <param name="inProgress">For each file being scanned, the fraction of its sheets that is finished (0 to 1).</param>
    /// <returns>A value from 0 to 1; 0 when the batch is empty.</returns>
    public static double Fraction(int filesDone, int totalFiles, IEnumerable<double> inProgress)
    {
        ArgumentNullException.ThrowIfNull(inProgress);
        if (totalFiles <= 0)
        {
            return 0;
        }

        double partial = 0;
        foreach (double fraction in inProgress)
        {
            partial += Math.Clamp(fraction, 0, 1);
        }

        return Math.Clamp((filesDone + partial) / totalFiles, 0, 1);
    }

    /// <summary>Gets the time the scan still needs, or null when it is too early or the scan is done.</summary>
    /// <param name="filesDone">Files that are finished.</param>
    /// <param name="fraction">The fraction done, from <see cref="Fraction"/>.</param>
    /// <returns>The remaining time; null until at least one file is done and the scan ran for <see cref="MinimumRunningTime"/>.</returns>
    public TimeSpan? GetRemaining(int filesDone, double fraction)
    {
        TimeSpan elapsed = Elapsed;
        if (filesDone < 1 || elapsed < MinimumRunningTime || fraction <= 0 || fraction >= 1)
        {
            return null;
        }

        return elapsed * ((1 - fraction) / fraction);
    }

    /// <summary>Gets the rounded, localized remaining time, for example "Còn khoảng 25 giây" or "Còn khoảng 2 phút".</summary>
    /// <param name="filesDone">Files that are finished.</param>
    /// <param name="fraction">The fraction done, from <see cref="Fraction"/>.</param>
    /// <returns>The text, or null when no remaining time is shown yet.</returns>
    public string? GetRemainingText(int filesDone, double fraction) =>
        GetRemaining(filesDone, fraction) is { } remaining ? FormatRemaining(remaining) : null;

    /// <summary>
    /// Rounds a remaining time and words it: under a minute it is rounded up to a multiple of 5 seconds, from a minute on
    /// it is rounded to whole minutes (at least 1).
    /// </summary>
    /// <param name="remaining">The remaining time.</param>
    /// <returns>The localized text.</returns>
    public static string FormatRemaining(TimeSpan remaining)
    {
        double seconds = Math.Max(0, remaining.TotalSeconds);
        if (seconds < SecondsPerMinute)
        {
            int rounded = Math.Max(SecondsStep, (int)Math.Ceiling(seconds / SecondsStep) * SecondsStep);
            if (rounded < SecondsPerMinute)
            {
                return string.Format(CultureInfo.CurrentCulture, _secondsFormat, rounded);
            }

            // 56 to 59.9 seconds round up to a full minute; "60 giây" would read oddly.
            return string.Format(CultureInfo.CurrentCulture, _minutesFormat, 1);
        }

        int minutes = Math.Max(1, (int)Math.Round(seconds / SecondsPerMinute, MidpointRounding.AwayFromZero));
        return string.Format(CultureInfo.CurrentCulture, _minutesFormat, minutes);
    }
}
