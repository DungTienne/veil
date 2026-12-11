using Veil.Core.Model;

namespace Veil.Core.Tests.Detection;

/// <summary>Builders shared by the detection tests. All values are fake.</summary>
internal static class DetectionTestData
{
    public static BuiltInRule Rule(FindingKind kind, bool enabled = true) =>
        new($"builtin.{kind}", kind.ToString(), enabled, new RedactionOptions(RedactionMethod.MaskAll), kind);

    public static KeywordRule Keywords(
        IReadOnlyList<string> values, bool caseSensitive = false, bool wholeWord = true, bool enabled = true, string id = "custom.keyword") =>
        new(id, "Keywords", enabled, new RedactionOptions(RedactionMethod.MaskAll), values, caseSensitive, wholeWord);

    public static PatternRule Pattern(string pattern, bool isRegex = false, bool enabled = true, string id = "custom.pattern") =>
        new(id, "Pattern", enabled, new RedactionOptions(RedactionMethod.MaskAll), pattern, isRegex);

    public static LabelRule Labels(
        IReadOnlyList<string> labels, LabelValueEnd end = LabelValueEnd.EndOfLine, int wordCount = 3, bool enabled = true, string id = "custom.label") =>
        new(id, "Labels", enabled, new RedactionOptions(RedactionMethod.MaskAll), labels, end, wordCount);

    public static TextSegment Segment(string text, string? context = null) =>
        new(new TextLocation("doc", 0), text, context);

    /// <summary>A clock that always returns the same moment, so birth-year checks are repeatable.</summary>
    public sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;

        public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;
    }
}
