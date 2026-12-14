using System.Runtime.CompilerServices;
using Xunit;

namespace Veil.Core.Tests.Performance;

/// <summary>
/// Switches the performance tests on. They generate large files and take minutes, so they run only when the environment
/// variable <c>VEIL_PERF</c> is <c>1</c> (and should then run in Release, filtered by namespace).
/// </summary>
public static class PerfGate
{
    /// <summary>The name of the environment variable.</summary>
    public const string VariableName = "VEIL_PERF";

    /// <summary>Why a performance test did not run.</summary>
    public const string SkipReason = "Performance test: set VEIL_PERF=1 (and run in Release) to run it.";

    /// <summary>Gets a value indicating whether the performance tests are on. Read by xUnit before a test is created.</summary>
    public static bool Enabled => Environment.GetEnvironmentVariable(VariableName) == "1";
}

/// <summary>A fact that is skipped, without any set-up, unless <see cref="PerfGate.Enabled"/>.</summary>
[AttributeUsage(AttributeTargets.Method)]
public sealed class PerfFactAttribute : FactAttribute
{
    /// <summary>Creates the attribute.</summary>
    /// <param name="sourceFilePath">Source file of the test (filled in by the compiler).</param>
    /// <param name="sourceLineNumber">Line of the test (filled in by the compiler).</param>
    public PerfFactAttribute([CallerFilePath] string? sourceFilePath = null, [CallerLineNumber] int sourceLineNumber = -1)
        : base(sourceFilePath, sourceLineNumber)
    {
        Skip = PerfGate.SkipReason;
        SkipUnless = nameof(PerfGate.Enabled);
        SkipType = typeof(PerfGate);
    }
}

/// <summary>The performance tests run one at a time, so one never slows another down.</summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class PerfSerial
{
    /// <summary>The name of the collection.</summary>
    public const string Name = "Performance";
}
