using Veil.Core.Model;

namespace Veil.Core.Tests.Detection;

/// <summary>Builders shared by the detection tests. All values are fake.</summary>
internal static class DetectionTestData
{
    public static BuiltInRule Rule(FindingKind kind, bool enabled = true) =>
        new($"builtin.{kind}", kind.ToString(), enabled, new RedactionOptions(RedactionMethod.MaskAll), kind);

    public static TextSegment Segment(string text, string? context = null) =>
        new(new TextLocation("doc", 0), text, context);

    /// <summary>A clock that always returns the same moment, so birth-year checks are repeatable.</summary>
    public sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;

        public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;
    }
}
