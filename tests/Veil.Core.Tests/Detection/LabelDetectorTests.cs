using Veil.Core.Detection;
using Veil.Core.Model;
using Xunit;

namespace Veil.Core.Tests.Detection;

public sealed class LabelDetectorTests
{
    private static Finding[] Detect(LabelRule rule, string text) =>
        [.. new LabelDetector(rule).Detect(DetectionTestData.Segment(text))];

    private static string[] Values(LabelRule rule, string text) => [.. Detect(rule, text).Select(finding => finding.Value)];

    private static LabelRule Rule(string label = "Họ tên", LabelValueEnd end = LabelValueEnd.EndOfLine, int wordCount = 3) =>
        DetectionTestData.Labels([label], end, wordCount);

    [Fact]
    public void Detect_Label_ReturnsOnlyTheValue()
    {
        var rule = DetectionTestData.Labels(["Họ tên"], id: "lab-1");

        var finding = Assert.Single(Detect(rule, "Họ tên: Nguyễn Văn An"));

        Assert.Equal(FindingKind.Custom, finding.Kind);
        Assert.Equal(Confidence.High, finding.Confidence);
        Assert.Equal("lab-1", finding.RuleId);
        Assert.Equal(8, finding.Start);
        Assert.Equal("Nguyễn Văn An", finding.Value);
        Assert.Equal(finding.Value.Length, finding.Length);
    }

    [Theory]
    [InlineData("Họ tên: Nguyễn Văn An")]
    [InlineData("Họ tên:Nguyễn Văn An")]
    [InlineData("Họ tên Nguyễn Văn An")]
    [InlineData("Họ tên - Nguyễn Văn An")]
    [InlineData("Họ tên – Nguyễn Văn An")]
    [InlineData("Họ tên=Nguyễn Văn An")]
    [InlineData("Họ tên   :   Nguyễn Văn An")]
    [InlineData("Họ tên:\tNguyễn Văn An")]
    [InlineData("Họ tên:\u00A0Nguyễn Văn An")]
    [InlineData("HỌ TÊN: Nguyễn Văn An")]
    [InlineData("họ  tên: Nguyễn Văn An")]
    public void Detect_SeparatorAndCaseVariants_ReturnsSameValue(string text)
    {
        Assert.Equal(["Nguyễn Văn An"], Values(Rule(), text));
    }

    [Fact]
    public void Detect_LabelTypedWithColon_ColonIsIgnored()
    {
        Assert.Equal(["An"], Values(Rule("Họ tên:"), "Họ tên: An"));
        Assert.Equal(["An"], Values(Rule("Họ tên :"), "Họ tên An"));
    }

    [Fact]
    public void Detect_DiacriticsAreSignificant()
    {
        Assert.Empty(Detect(Rule("Ten"), "Tên: An"));
        Assert.Empty(Detect(Rule("Tên"), "Ten: An"));
    }

    [Fact]
    public void Detect_LabelThatIsNotAWholeWord_DoesNotMatch()
    {
        Assert.Empty(Detect(Rule("Tên"), "Sultên: An"));
        Assert.Empty(Detect(Rule("Tên"), "Tênh: An"));
        Assert.Empty(Detect(Rule("Họ tên"), "Tên: An"));
    }

    [Fact]
    public void Detect_LongerLabelWinsOverShorterAtSamePlace()
    {
        var rule = DetectionTestData.Labels(["Tên", "Họ tên", "Họ và tên"]);

        Assert.Equal(["Nguyễn Văn An"], Values(rule, "Họ và tên: Nguyễn Văn An"));
        Assert.Equal(["Nguyễn Văn An"], Values(rule, "Họ tên: Nguyễn Văn An"));
    }

    [Fact]
    public void Detect_ValueIsTrimmed()
    {
        var finding = Assert.Single(Detect(Rule(), "Họ tên:    An   \t "));

        Assert.Equal("An", finding.Value);
        Assert.Equal(11, finding.Start);
    }

    [Fact]
    public void Detect_EndOfLine_StopsAtLineBreak()
    {
        Assert.Equal(["An Bình", "Cường"], Values(Rule(), "Họ tên: An Bình\nHọ tên: Cường\r\nĐịa chỉ: Hà Nội"));
    }

    [Fact]
    public void Detect_EndOfLine_TakesRestOfLineIncludingLaterText()
    {
        // Known limitation: everything up to the line break is the value.
        Assert.Equal(["An, SĐT: 0912 345 678"], Values(Rule(), "Họ tên: An, SĐT: 0912 345 678"));
    }

    [Fact]
    public void Detect_LabelAtEndOfLine_DoesNotTakeNextLine()
    {
        Assert.Empty(Detect(Rule(), "Họ tên:\nNguyễn Văn An"));
        Assert.Empty(Detect(Rule(), "Họ tên:   \r\nNguyễn Văn An"));
        Assert.Empty(Detect(Rule(), "Họ tên:"));
        Assert.Empty(Detect(Rule(), "Họ tên"));
        Assert.Empty(Detect(Rule(), "Họ tên:    "));
    }

    [Fact]
    public void Detect_ExcelCellWithNewlines_EachLabelOwnLine()
    {
        var rule = DetectionTestData.Labels(["Họ tên", "SĐT"]);

        Assert.Equal(["An", "0912 345 678"], Values(rule, "Họ tên: An\nSĐT: 0912 345 678\nGhi chú: không"));
    }

    [Fact]
    public void Detect_Punctuation_StopsAtCommaSemicolonBangAndQuestion()
    {
        var rule = Rule("SĐT", LabelValueEnd.Punctuation);

        Assert.Equal(["0912 345 678"], Values(rule, "SĐT: 0912 345 678, địa chỉ Hà Nội"));
        Assert.Equal(["0912"], Values(rule, "SĐT: 0912; xong"));
        Assert.Equal(["0912"], Values(rule, "SĐT: 0912! xong"));
        Assert.Equal(["0912"], Values(rule, "SĐT: 0912? xong"));
    }

    [Fact]
    public void Detect_Punctuation_StopsAtDotOnlyBeforeWhitespaceOrEnd()
    {
        var rule = Rule("SĐT", LabelValueEnd.Punctuation);

        Assert.Equal(["0912.345.678"], Values(rule, "SĐT: 0912.345.678, ok"));
        Assert.Equal(["0912.345.678"], Values(rule, "SĐT: 0912.345.678. Hết"));
        Assert.Equal(["0912.345.678"], Values(rule, "SĐT: 0912.345.678."));
        Assert.Equal(["0912"], Values(rule, "SĐT: 0912.\nHết"));
    }

    [Fact]
    public void Detect_Punctuation_StopsAtLineBreak()
    {
        Assert.Equal(["An Bình"], Values(Rule(end: LabelValueEnd.Punctuation), "Họ tên: An Bình\nPhòng IT"));
    }

    [Fact]
    public void Detect_Punctuation_ValueStartingWithPunctuation_ReturnsNothing()
    {
        Assert.Empty(Detect(Rule(end: LabelValueEnd.Punctuation), "Họ tên: , An"));
    }

    [Fact]
    public void Detect_WordCount_TakesGivenNumberOfWords()
    {
        var rule = Rule(end: LabelValueEnd.WordCount, wordCount: 3);

        Assert.Equal(["Nguyễn Văn An"], Values(rule, "Họ tên: Nguyễn Văn An làm việc tại ABC"));
        Assert.Equal(["Nguyễn  Văn   An"], Values(rule, "Họ tên: Nguyễn  Văn   An làm việc"));
    }

    [Fact]
    public void Detect_WordCountOne_TakesFirstWord()
    {
        Assert.Equal(["Nguyễn"], Values(Rule(end: LabelValueEnd.WordCount, wordCount: 1), "Họ tên: Nguyễn Văn An"));
    }

    [Fact]
    public void Detect_WordCount_FewerWordsThanRequested_TakesWhatIsThere()
    {
        var rule = Rule(end: LabelValueEnd.WordCount, wordCount: 3);

        Assert.Equal(["An Bình"], Values(rule, "Họ tên: An Bình"));
        Assert.Equal(["An Bình"], Values(rule, "Họ tên: An Bình   \nCường Dũng Em"));
    }

    [Fact]
    public void Detect_WordCount_DoesNotCrossLineBreak()
    {
        var rule = Rule(end: LabelValueEnd.WordCount, wordCount: 3);

        Assert.Equal(["An"], Values(rule, "Họ tên: An\nBình Cường"));
        Assert.Empty(Detect(rule, "Họ tên:\nAn Bình Cường"));
    }

    [Fact]
    public void Detect_MultipleLabelsInOneRule_FindsEach()
    {
        var rule = DetectionTestData.Labels(["Họ tên", "SĐT"], LabelValueEnd.Punctuation);

        Assert.Equal(["An", "0912"], Values(rule, "Họ tên: An, SĐT: 0912, hết"));
    }

    [Fact]
    public void Detect_LabelInsideValueOfPreviousLabel_IsPartOfThatValue()
    {
        var rule = DetectionTestData.Labels(["Họ tên", "SĐT"]);

        var finding = Assert.Single(Detect(rule, "Họ tên: An, SĐT: 0912"));

        Assert.Equal("An, SĐT: 0912", finding.Value);
    }

    [Fact]
    public void Detect_SameLabelTwiceInSegment_FindsBoth()
    {
        Assert.Equal(["An", "Bình"], Values(Rule(end: LabelValueEnd.Punctuation), "Họ tên: An, họ tên: Bình"));
    }

    [Fact]
    public void Detect_DecomposedText_MatchesAndReturnsOriginalOffsets()
    {
        string text = "Ho\u0323 te\u0302n: Nguye\u0302\u0303n Va\u0306n An";

        var finding = Assert.Single(Detect(Rule(), text));

        Assert.Equal("Nguye\u0302\u0303n Va\u0306n An", finding.Value);
        Assert.Equal(10, finding.Start);
        Assert.Equal(text.Length - 10, finding.Length);
    }

    [Fact]
    public void Detect_DecomposedLabel_MatchesComposedText()
    {
        Assert.Equal(["An"], Values(Rule("Ho\u0323 te\u0302n"), "Họ tên: An"));
    }

    [Fact]
    public void Detect_LoneSurrogateInText_DoesNotThrow()
    {
        Assert.Equal(["An \uD800"], Values(Rule(), "Họ tên: An \uD800"));
    }

    [Fact]
    public void Detect_LineSeparatorCharacter_EndsLine()
    {
        string lineSeparator = ((char)0x2028).ToString();

        Assert.Equal(["An"], Values(Rule(), "Họ tên: An" + lineSeparator + "Bình"));
    }

    [Fact]
    public void Detect_NoUsableLabels_ReturnsEmpty()
    {
        Assert.Empty(Detect(DetectionTestData.Labels([]), "Họ tên: An"));
        Assert.Empty(Detect(DetectionTestData.Labels(["", " : "]), "Họ tên: An"));
    }

    [Theory]
    [InlineData("")]
    [InlineData("Không có nhãn nào ở đây")]
    public void Detect_NoLabelInText_ReturnsEmpty(string text)
    {
        Assert.Empty(Detect(Rule(), text));
    }

    [Fact]
    public void Detect_Parallel_IsThreadSafe()
    {
        var detector = new LabelDetector(Rule());
        var counts = new int[200];

        Parallel.For(0, counts.Length, i =>
        {
            counts[i] = detector.Detect(DetectionTestData.Segment($"Họ tên: An {i}")).Count();
        });

        Assert.All(counts, count => Assert.Equal(1, count));
    }

    [Fact]
    public void Detect_NullSegment_Throws()
    {
        Assert.Throws<ArgumentNullException>(() => new LabelDetector(Rule()).Detect(null!));
    }

    [Fact]
    public void Constructor_NullRule_Throws()
    {
        Assert.Throws<ArgumentNullException>(() => new LabelDetector(null!));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void Constructor_WordCountBelowOne_Throws(int wordCount)
    {
        Assert.Throws<ArgumentException>(() => new LabelDetector(Rule(end: LabelValueEnd.WordCount, wordCount: wordCount)));
    }

    [Fact]
    public void Constructor_WordCountIgnoredForOtherEnds()
    {
        Assert.Single(Detect(Rule(wordCount: 0), "Họ tên: An"));
    }
}
