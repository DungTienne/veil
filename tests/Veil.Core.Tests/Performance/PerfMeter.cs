using System.Diagnostics;
using System.Globalization;
using Xunit;

namespace Veil.Core.Tests.Performance;

/// <summary>What one measurement saw.</summary>
/// <param name="Name">The name of the scenario.</param>
/// <param name="Elapsed">Wall-clock time.</param>
/// <param name="PeakWorkingSet">The highest working set of the process that was sampled during the measurement, in bytes.</param>
/// <param name="StartWorkingSet">The working set when it started, in bytes.</param>
/// <param name="PeakManaged">The highest managed heap size that was sampled during the measurement, in bytes.</param>
/// <param name="StartManaged">The managed heap size when it started (after a collection), in bytes.</param>
/// <param name="LifetimePeakWorkingSet">The highest working set of the whole process so far, in bytes.</param>
public sealed record PerfResult(
    string Name,
    TimeSpan Elapsed,
    long PeakWorkingSet,
    long StartWorkingSet,
    long PeakManaged,
    long StartManaged,
    long LifetimePeakWorkingSet)
{
    private const double MegaByte = 1024d * 1024d;

    /// <summary>Gets the peak working set in megabytes.</summary>
    public double PeakWorkingSetMb => PeakWorkingSet / MegaByte;

    /// <summary>Gets the peak managed heap in megabytes.</summary>
    public double PeakManagedMb => PeakManaged / MegaByte;

    /// <summary>Formats the numbers as one line (no document content).</summary>
    /// <param name="extra">More facts of the scenario, for example the number of findings.</param>
    public string Describe(string? extra = null) =>
        string.Create(
            CultureInfo.InvariantCulture,
            $"[perf] {Name}: {Elapsed.TotalSeconds:F2} s | working set peak {PeakWorkingSetMb:F0} MB (start {StartWorkingSet / MegaByte:F0}) | managed peak {PeakManagedMb:F0} MB (start {StartManaged / MegaByte:F0}) | process lifetime peak {LifetimePeakWorkingSet / MegaByte:F0} MB{(extra is null ? string.Empty : " | " + extra)}");
}

/// <summary>
/// Measures a block of work: time with a <see cref="Stopwatch"/>, and memory by sampling the working set and the managed heap
/// on a background thread (the peak working set of the process alone would include the generation of the test file).
/// </summary>
public sealed class PerfMeter : IDisposable
{
    private const int SampleIntervalMs = 20;

    private readonly string _name;
    private readonly Stopwatch _watch = new();
    private readonly Thread _sampler;
    private readonly long _startWorkingSet;
    private readonly long _startManaged;
    private volatile bool _stop;
    private long _peakWorkingSet;
    private long _peakManaged;

    private PerfMeter(string name)
    {
        _name = name;

        // Start from a clean heap so the numbers belong to the measured work.
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();

        _startWorkingSet = Environment.WorkingSet;
        _startManaged = GC.GetTotalMemory(forceFullCollection: false);
        _peakWorkingSet = _startWorkingSet;
        _peakManaged = _startManaged;
        _sampler = new Thread(Sample) { IsBackground = true, Name = "PerfMeter sampler", Priority = ThreadPriority.AboveNormal };
        _sampler.Start();
        _watch.Start();
    }

    /// <summary>Starts measuring.</summary>
    /// <param name="name">The name of the scenario.</param>
    public static PerfMeter Start(string name) => new(name);

    /// <summary>Measures one asynchronous operation and writes the numbers to the test output.</summary>
    /// <typeparam name="T">The result of the operation.</typeparam>
    /// <param name="name">The name of the scenario.</param>
    /// <param name="work">The operation.</param>
    /// <param name="describe">Facts about the result that go in the same line (counts, never values).</param>
    public static async Task<(T Value, PerfResult Result)> RunAsync<T>(string name, Func<Task<T>> work, Func<T, string>? describe = null)
    {
        ArgumentNullException.ThrowIfNull(work);

        using var meter = Start(name);
        T value = await work();
        PerfResult result = meter.Stop();
        Report(result.Describe(describe?.Invoke(value)));
        return (value, result);
    }

    /// <summary>Stops measuring.</summary>
    /// <returns>The numbers.</returns>
    public PerfResult Stop()
    {
        _watch.Stop();
        _stop = true;
        _sampler.Join();
        Observe();
        using Process process = Process.GetCurrentProcess();
        return new PerfResult(_name, _watch.Elapsed, _peakWorkingSet, _startWorkingSet, _peakManaged, _startManaged, process.PeakWorkingSet64);
    }

    /// <summary>Writes a line to the output of the running test.</summary>
    /// <param name="line">The text.</param>
    public static void Report(string line)
    {
        TestContext.Current.SendDiagnosticMessage(line);
        Console.Error.WriteLine(line);

        // A passing test shows no output with the Microsoft Testing Platform, so the numbers are also appended to a file.
        File.AppendAllText(LogPath, $"{DateTime.Now:HH:mm:ss} {line}{Environment.NewLine}");
    }

    /// <summary>Gets the file that collects the numbers: <c>VEIL_PERF_LOG</c> when set, else <c>veil-perf.log</c> in the temp folder.</summary>
    public static string LogPath { get; } =
        Environment.GetEnvironmentVariable("VEIL_PERF_LOG") is { Length: > 0 } custom ? custom : Path.Combine(Path.GetTempPath(), "veil-perf.log");

    /// <inheritdoc />
    public void Dispose()
    {
        _stop = true;
        if (_sampler.IsAlive)
        {
            _sampler.Join();
        }
    }

    private void Sample()
    {
        while (!_stop)
        {
            Observe();
            Thread.Sleep(SampleIntervalMs);
        }
    }

    private void Observe()
    {
        long workingSet = Environment.WorkingSet;
        long managed = GC.GetTotalMemory(forceFullCollection: false);
        if (workingSet > Interlocked.Read(ref _peakWorkingSet))
        {
            Interlocked.Exchange(ref _peakWorkingSet, workingSet);
        }

        if (managed > Interlocked.Read(ref _peakManaged))
        {
            Interlocked.Exchange(ref _peakManaged, managed);
        }
    }
}
