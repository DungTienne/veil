using Veil.Core.Model;
using Veil.Core.Pipeline;
using Veil.Core.Profiles;
using Veil.Core.Tests.Detection;
using Xunit;

namespace Veil.Core.Tests.Pipeline;

/// <summary>Builders shared by the pipeline tests. All values are fake.</summary>
internal static class PipelineTestData
{
    /// <summary>The sample text of mockups/paste-text.html (line breaks are \n).</summary>
    public const string MockupText =
        "Chào anh, em gửi danh sách khách hàng cần gọi lại tuần này:\n"
        + "\n"
        + "1. Chị Nguyễn Thu Hà - SĐT 0912 345 678, email nguyen.thu.ha@gmail.com. Khách cũ của Công ty TNHH Minh Phát, cần xác minh lại CCCD 001095012345.\n"
        + "2. Anh Trần Minh Quân - +84 987 654 321, phụ trách kế toán bên đối tác (ketoan@minhphat.com.vn).\n"
        + "\n"
        + "Nếu khách hỏi thì cho số tổng đài 1900 6868 nhé.";

    /// <summary>The expected cleaned mockup text with the default profile and "1900 6868" on the allowlist.</summary>
    public const string MockupCleanedText =
        "Chào anh, em gửi danh sách khách hàng cần gọi lại tuần này:\n"
        + "\n"
        + "1. Chị Nguyễn Thu Hà - SĐT [SĐT_001], email [EMAIL_001]. Khách cũ của Công ty TNHH Minh Phát, cần xác minh lại CCCD ************.\n"
        + "2. Anh Trần Minh Quân - [SĐT_002], phụ trách kế toán bên đối tác ([EMAIL_002]).\n"
        + "\n"
        + "Nếu khách hỏi thì cho số tổng đài 1900 6868 nhé.";

    public static Profile Default(params AllowlistEntry[] allowlist) =>
        DefaultProfile.Create("test") with { Allowlist = allowlist };

    public static Profile MockupProfile() => Default(new AllowlistEntry("1900 6868", "Hotline"));

    /// <summary>The default profile followed by extra rules.</summary>
    public static Profile WithRules(IEnumerable<Rule> extraRules, params AllowlistEntry[] allowlist)
    {
        Profile profile = DefaultProfile.Create("test");
        return profile with { Rules = [.. profile.Rules, .. extraRules], Allowlist = allowlist };
    }

    public static Profile OnlyRules(params Rule[] rules) => new("test", rules, []);

    public static Finding Finding(
        int start,
        int length,
        string? ruleId = "r1",
        FindingKind kind = FindingKind.Custom,
        Confidence confidence = Confidence.High,
        string? value = null,
        int line = 0) =>
        new(new TextLocation("text", line), start, length, kind, value ?? new string('x', length), confidence, ruleId);

    public static Dictionary<string, int> Order(params string[] ruleIds) =>
        ruleIds.Select((id, index) => (id, index)).ToDictionary(pair => pair.id, pair => pair.index);

    public static TextSegment Segment(string text, int line = 0) => new(new TextLocation("text", line), text);

    public static BuiltInRule BuiltIn(string id, FindingKind kind, RedactionMethod method, string? label = null) =>
        new(id, kind.ToString(), true, new RedactionOptions(method, label), kind);

    public static KeywordRule Keywords(string id, RedactionMethod method, string label, params string[] values) =>
        new(id, id, true, new RedactionOptions(method, label), values);

    // Reuse of the detection helpers keeps rule construction in one place.
    public static PatternRule Regex(string id, string pattern) => DetectionTestData.Pattern(pattern, isRegex: true, id: id);

    /// <summary>Cleans a text with the cancellation token of the running test.</summary>
    public static TextCleanResult Run(this TextCleaner cleaner, string text) =>
        cleaner.Clean(text, TestContext.Current.CancellationToken);
}
