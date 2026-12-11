using Veil.Core.Detection;
using Veil.Core.Model;
using Xunit;

namespace Veil.Core.Tests.Detection;

public sealed class KeywordDetectorTests
{
    private static Finding[] Detect(KeywordRule rule, string text) =>
        [.. new KeywordDetector(rule).Detect(DetectionTestData.Segment(text))];

    private static string[] Values(KeywordRule rule, string text) => [.. Detect(rule, text).Select(finding => finding.Value)];

    [Fact]
    public void Detect_Keyword_ReturnsCustomHighConfidenceFinding()
    {
        var rule = DetectionTestData.Keywords(["Công ty ABC"], id: "kw-1");

        var finding = Assert.Single(Detect(rule, "Hợp đồng với Công ty ABC đã ký."));

        Assert.Equal(FindingKind.Custom, finding.Kind);
        Assert.Equal(Confidence.High, finding.Confidence);
        Assert.Equal("kw-1", finding.RuleId);
        Assert.Equal(13, finding.Start);
        Assert.Equal("Công ty ABC".Length, finding.Length);
        Assert.Equal("Công ty ABC", finding.Value);
        Assert.Equal(new TextLocation("doc", 0), finding.Location);
    }

    [Fact]
    public void Detect_DefaultIsCaseInsensitive_ReturnsOriginalCase()
    {
        var rule = DetectionTestData.Keywords(["công ty abc"]);

        Assert.Equal(["CÔNG TY ABC"], Values(rule, "Gửi CÔNG TY ABC"));
    }

    [Fact]
    public void Detect_CaseSensitive_RequiresSameCase()
    {
        var rule = DetectionTestData.Keywords(["Alpha"], caseSensitive: true);

        Assert.Equal(["Alpha"], Values(rule, "alpha Alpha ALPHA"));
    }

    [Fact]
    public void Detect_WholeWord_DoesNotMatchInsideLongerWord()
    {
        var rule = DetectionTestData.Keywords(["An"]);

        var finding = Assert.Single(Detect(rule, "Anh và An"));

        Assert.Equal(7, finding.Start);
    }

    [Fact]
    public void Detect_WholeWordOff_MatchesInsideWords()
    {
        var rule = DetectionTestData.Keywords(["An"], wholeWord: false);

        Assert.Equal(2, Detect(rule, "Anh và An").Length);
    }

    [Fact]
    public void Detect_DiacriticsAreSignificant()
    {
        var rule = DetectionTestData.Keywords(["An"]);

        Assert.Empty(Detect(rule, "Ân Ấn"));
        Assert.Single(Detect(DetectionTestData.Keywords(["Ân"]), "An Ân"));
    }

    [Fact]
    public void Detect_VietnameseLetterD_IsCaseInsensitive()
    {
        var rule = DetectionTestData.Keywords(["đỗ"]);

        Assert.Equal(["ĐỖ"], Values(rule, "Anh ĐỖ"));
    }

    [Theory]
    [InlineData("Công  ty   ABC")]
    [InlineData("Công ty ABC")]
    [InlineData("Công\tty   ABC")]
    [InlineData("Công\nty ABC")]
    public void Detect_WhitespaceInKeyword_MatchesAnyRunOfWhitespace(string text)
    {
        var rule = DetectionTestData.Keywords(["Công ty ABC"]);

        Assert.Equal([text], Values(rule, text));
    }

    [Fact]
    public void Detect_KeywordWithOuterAndInnerSpaces_IsTrimmedAndCollapsed()
    {
        var rule = DetectionTestData.Keywords(["  Công   ty ABC \t"]);

        Assert.Single(Detect(rule, "Công ty ABC"));
    }

    [Fact]
    public void Detect_OverlappingKeywords_LongerWins()
    {
        var rule = DetectionTestData.Keywords(["Công ty ABC", "Công ty ABC Việt Nam", "Công ty"]);

        Assert.Equal(["Công ty ABC Việt Nam"], Values(rule, "Công ty ABC Việt Nam"));
        Assert.Equal(["Công ty ABC"], Values(rule, "Công ty ABC Hà Nội"));
    }

    [Fact]
    public void Detect_OverlappingKeywordsWithDifferentBoundaryKinds_LongerWins()
    {
        // "(VN)" ends on a symbol, so the two keywords are matched by different regexes and merged afterwards.
        var rule = DetectionTestData.Keywords(["Công ty ABC", "Công ty ABC (VN)"]);

        Assert.Equal(["Công ty ABC (VN)"], Values(rule, "Công ty ABC (VN)"));
        Assert.Equal(["Công ty ABC"], Values(rule, "Công ty ABC (HK)"));
    }

    [Fact]
    public void Detect_KeywordsOfDifferentBoundaryKinds_ReturnsAllInTextOrder()
    {
        var rule = DetectionTestData.Keywords(["(VN)", "Alpha", "C++", "+84"]);

        Assert.Equal(["Alpha", "(VN)", "C++", "+84"], Values(rule, "Alpha (VN) C++ +84"));
    }

    [Fact]
    public void Detect_KeywordsWithRegexCharacters_AreMatchedLiterally()
    {
        var rule = DetectionTestData.Keywords(["C++", "(VN)", "a.b", "[x]"]);

        Assert.Equal(["C++", "(VN)", "a.b", "[x]"], Values(rule, "C++ (VN) a.b [x] aXb"));
    }

    [Fact]
    public void Detect_KeywordStartingWithLetter_StillNeedsLeadingBoundary()
    {
        var rule = DetectionTestData.Keywords(["C++"]);

        Assert.Empty(Detect(rule, "AC++"));
        Assert.Single(Detect(rule, "Học C++11"));
    }

    [Fact]
    public void Detect_KeywordStartingWithSymbol_NeedsNoLeadingBoundary()
    {
        var rule = DetectionTestData.Keywords(["(VN)"]);

        Assert.Single(Detect(rule, "Công ty(VN)"));
    }

    [Fact]
    public void Detect_DecomposedDocumentText_MatchesAndReturnsOriginalText()
    {
        var rule = DetectionTestData.Keywords(["Nguyễn Văn An"]);
        string text = "Họ: Nguyễn Văn An.";

        var finding = Assert.Single(Detect(rule, text));

        Assert.Equal("Nguyễn Văn An", finding.Value);
        Assert.Equal(4, finding.Start);
        Assert.Equal(finding.Value.Length, finding.Length);
        Assert.Equal(finding.Value, text.Substring(finding.Start, finding.Length));
    }

    [Fact]
    public void Detect_DecomposedKeyword_MatchesComposedText()
    {
        var rule = DetectionTestData.Keywords(["Nguyễn"]);

        Assert.Equal(["Nguyễn"], Values(rule, "Anh Nguyễn"));
    }

    [Fact]
    public void Detect_DecomposedTextWithDifferentAccent_DoesNotMatch()
    {
        var rule = DetectionTestData.Keywords(["An"]);

        Assert.Empty(Detect(rule, "Ân"));
    }

    [Fact]
    public void Detect_LoneSurrogateInText_DoesNotThrow()
    {
        var rule = DetectionTestData.Keywords(["An"]);

        var finding = Assert.Single(Detect(rule, "\uD800 An \uDC00"));

        Assert.Equal(2, finding.Start);
    }

    [Fact]
    public void Detect_ThousandKeywords_FindsOnlyListedOnes()
    {
        string[] keywords = [.. Enumerable.Range(0, 1500).Select(i => $"Khách {i:D4}"), "Công ty (VN)"];
        var rule = DetectionTestData.Keywords(keywords);

        Assert.Equal(["Khách 0042", "Khách 1499", "Công ty (VN)"], Values(rule, "A Khách 0042, Khách 1499, Khách 1500, Công ty (VN)"));
    }

    [Fact]
    public void Detect_BlankAndDuplicateKeywords_AreIgnored()
    {
        var rule = DetectionTestData.Keywords(["", "   ", "An", "an", "AN"]);

        Assert.Single(Detect(rule, "An"));
    }

    [Fact]
    public void Detect_CaseSensitiveDuplicatesDifferingInCase_AreBothKept()
    {
        var rule = DetectionTestData.Keywords(["An", "an"], caseSensitive: true);

        Assert.Equal(["An", "an"], Values(rule, "An an AN"));
    }

    [Theory]
    [InlineData("")]
    [InlineData("Không có gì")]
    public void Detect_NothingToFind_ReturnsEmpty(string text)
    {
        Assert.Empty(Detect(DetectionTestData.Keywords(["Công ty ABC"]), text));
    }

    [Fact]
    public void Detect_NoUsableKeywords_ReturnsEmpty()
    {
        Assert.Empty(Detect(DetectionTestData.Keywords([]), "bất kỳ"));
        Assert.Empty(Detect(DetectionTestData.Keywords(["", "  "]), "bất kỳ"));
    }

    [Fact]
    public void Detect_SameKeywordTwice_ReturnsBothMatches()
    {
        var rule = DetectionTestData.Keywords(["ABC"]);

        Assert.Equal([0, 7], Detect(rule, "ABC và ABC").Select(finding => finding.Start));
    }

    [Fact]
    public void Detect_Parallel_IsThreadSafe()
    {
        var detector = new KeywordDetector(DetectionTestData.Keywords(["Công ty ABC", "(VN)"]));
        var counts = new int[200];

        Parallel.For(0, counts.Length, i =>
        {
            counts[i] = detector.Detect(DetectionTestData.Segment($"{i} Công ty ABC (VN)")).Count();
        });

        Assert.All(counts, count => Assert.Equal(2, count));
    }

    [Fact]
    public void Detect_NullSegment_Throws()
    {
        var detector = new KeywordDetector(DetectionTestData.Keywords(["a"]));

        Assert.Throws<ArgumentNullException>(() => detector.Detect(null!));
    }

    [Fact]
    public void Constructor_NullRule_Throws()
    {
        Assert.Throws<ArgumentNullException>(() => new KeywordDetector(null!));
    }
}
