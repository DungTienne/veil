using Veil.Core.Detection;
using Veil.Core.Model;
using Xunit;

namespace Veil.Core.Tests.Detection;

public sealed class PatternDetectorTests
{
    private static Finding[] Detect(PatternRule rule, string text) =>
        [.. new PatternDetector(rule).Detect(DetectionTestData.Segment(text))];

    private static string[] Values(PatternRule rule, string text) => [.. Detect(rule, text).Select(finding => finding.Value)];

    [Fact]
    public void Detect_Mask_ReturnsCustomHighConfidenceFinding()
    {
        var rule = DetectionTestData.Pattern("KH-####", id: "pat-1");

        var finding = Assert.Single(Detect(rule, "Mã: KH-1234."));

        Assert.Equal(FindingKind.Custom, finding.Kind);
        Assert.Equal(Confidence.High, finding.Confidence);
        Assert.Equal("pat-1", finding.RuleId);
        Assert.Equal(4, finding.Start);
        Assert.Equal(7, finding.Length);
        Assert.Equal("KH-1234", finding.Value);
    }

    [Fact]
    public void Detect_Mask_IgnoresCaseOfFixedLetters()
    {
        Assert.Equal(["KH-1234", "kh-5678"], Values(DetectionTestData.Pattern("KH-####"), "KH-1234 và kh-5678"));
    }

    [Theory]
    [InlineData("KH-12345")]
    [InlineData("KH-123")]
    [InlineData("XKH-1234")]
    [InlineData("KH-12a4")]
    public void Detect_MaskLookAlike_ReturnsNothing(string text)
    {
        Assert.Empty(Detect(DetectionTestData.Pattern("KH-####"), text));
    }

    [Fact]
    public void Detect_MaskLetterSymbol_MatchesVietnameseLetters()
    {
        var rule = DetectionTestData.Pattern("AA-###");

        Assert.Equal(["AB-123", "Đà-456", "ƯƠ-789"], Values(rule, "AB-123, Đà-456, ƯƠ-789, A1-000"));
    }

    [Fact]
    public void Detect_MaskStar_MatchesLetterOrDigit()
    {
        var rule = DetectionTestData.Pattern("ID-***");

        Assert.Equal(["ID-A1Ê", "ID-123"], Values(rule, "ID-A1Ê ID-123 ID-1_2 ID-12"));
    }

    [Fact]
    public void Detect_MaskWithSpace_MatchesAnyWhitespaceRun()
    {
        Assert.Equal(["KH  1234", "KH 1234"], Values(DetectionTestData.Pattern("KH ####"), "KH  1234 KH 1234 KH1234"));
    }

    [Fact]
    public void Detect_DecomposedText_MatchesAndReturnsOriginalValue()
    {
        var rule = DetectionTestData.Pattern("AA-###");
        string text = "Mã ḌÂ-123.";

        var finding = Assert.Single(Detect(rule, text));

        Assert.Equal("ḌÂ-123", finding.Value);
        Assert.Equal(3, finding.Start);
        Assert.Equal(finding.Value, text.Substring(finding.Start, finding.Length));
    }

    [Fact]
    public void Detect_Regex_ReturnsWholeMatch()
    {
        var rule = DetectionTestData.Pattern(@"0\d{9}", isRegex: true);

        Assert.Equal(["0912345678"], Values(rule, "SĐT 0912345678, 12345"));
    }

    [Fact]
    public void Detect_Regex_IsCaseSensitiveUnlessFlagged()
    {
        Assert.Equal(["KH-1"], Values(DetectionTestData.Pattern(@"KH-\d", isRegex: true), "KH-1 kh-2"));
        Assert.Equal(["KH-1", "kh-2"], Values(DetectionTestData.Pattern(@"(?i)KH-\d", isRegex: true), "KH-1 kh-2"));
    }

    [Fact]
    public void Detect_RegexThatCanMatchEmpty_SkipsEmptyMatches()
    {
        var rule = DetectionTestData.Pattern(@"\d*", isRegex: true);

        Assert.Equal(["12", "7"], Values(rule, "abc 12 d 7"));
    }

    [Fact]
    public void Detect_RegexOnDecomposedText_UsesComposedForm()
    {
        var rule = DetectionTestData.Pattern("Nguyễn", isRegex: true);

        var finding = Assert.Single(Detect(rule, "Anh Nguyễn"));

        Assert.Equal("Nguyễn", finding.Value);
        Assert.Equal(4, finding.Start);
    }

    [Fact]
    public void Detect_CatastrophicRegex_TimesOutAndCountsSegments()
    {
        var detector = new PatternDetector(DetectionTestData.Pattern("(a+)+$", isRegex: true), TimeSpan.FromMilliseconds(1));
        var segment = DetectionTestData.Segment(new string('a', 60) + "!");

        Assert.Empty(detector.Detect(segment));
        Assert.Equal(1, detector.TimedOutSegments);
        Assert.Empty(detector.Detect(segment));
        Assert.Equal(2, detector.TimedOutSegments);
    }

    [Fact]
    public void Detect_AfterTimeout_NextSegmentIsStillScanned()
    {
        var detector = new PatternDetector(DetectionTestData.Pattern("(a+)+$", isRegex: true), TimeSpan.FromMilliseconds(1));

        Assert.Empty(detector.Detect(DetectionTestData.Segment(new string('a', 60) + "!")));
        var finding = Assert.Single(detector.Detect(DetectionTestData.Segment("aa")));

        Assert.Equal("aa", finding.Value);
        Assert.Equal(1, detector.TimedOutSegments);
    }

    [Fact]
    public void Detect_FastRegex_DoesNotCountTimeout()
    {
        var detector = new PatternDetector(DetectionTestData.Pattern(@"\d+", isRegex: true));

        Assert.Single(detector.Detect(DetectionTestData.Segment("a 1")));
        Assert.Equal(0, detector.TimedOutSegments);
    }

    [Fact]
    public void DefaultMatchTimeout_Is200Milliseconds()
    {
        Assert.Equal(TimeSpan.FromMilliseconds(200), PatternDetector.DefaultMatchTimeout);
    }

    [Fact]
    public void Detect_EmptyText_ReturnsEmpty()
    {
        Assert.Empty(Detect(DetectionTestData.Pattern("KH-####"), string.Empty));
    }

    [Fact]
    public void Detect_Parallel_IsThreadSafe()
    {
        var detector = new PatternDetector(DetectionTestData.Pattern("KH-####"));
        var counts = new int[200];

        Parallel.For(0, counts.Length, i =>
        {
            counts[i] = detector.Detect(DetectionTestData.Segment($"{i}: KH-1234 KH-5678")).Count();
        });

        Assert.All(counts, count => Assert.Equal(2, count));
    }

    [Fact]
    public void Detect_NullSegment_Throws()
    {
        var detector = new PatternDetector(DetectionTestData.Pattern("#"));

        Assert.Throws<ArgumentNullException>(() => detector.Detect(null!));
    }

    [Fact]
    public void Constructor_NullRule_Throws()
    {
        Assert.Throws<ArgumentNullException>(() => new PatternDetector(null!));
    }

    [Theory]
    [InlineData("", false)]
    [InlineData("   ", true)]
    public void Constructor_BlankPattern_Throws(string pattern, bool isRegex)
    {
        Assert.Throws<ArgumentException>(() => new PatternDetector(DetectionTestData.Pattern(pattern, isRegex)));
    }

    [Fact]
    public void Constructor_InvalidRegex_ThrowsWithoutQuotingThePattern()
    {
        const string Pattern = "(secret-unclosed";

        var exception = Assert.Throws<ArgumentException>(() => new PatternDetector(DetectionTestData.Pattern(Pattern, isRegex: true)));

        Assert.DoesNotContain("secret", exception.Message, StringComparison.Ordinal);
        Assert.Null(exception.InnerException);
    }
}
