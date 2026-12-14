using Veil.Core.Model;
using Veil.Core.Pipeline;
using Xunit;

namespace Veil.Core.Tests.Pipeline;

/// <summary>The <see cref="Finding.Context"/> that the scanner attaches to every finding. All values are fake.</summary>
public sealed class ScannerContextTests
{
    private const string Phone = "0912345678";

    // Seven words of five letters, 42 characters with the spaces: more than the 40 characters of a context window.
    private const string Words = "abcde abcde abcde abcde abcde abcde abcde";

    private static FindingContext ContextOf(string text, Profile? profile = null)
    {
        var scanner = new Scanner(profile ?? PipelineTestData.Default());

        Finding finding = Assert.Single(scanner.Scan(PipelineTestData.Segment(text)).Findings);

        return Assert.IsType<FindingContext>(finding.Context);
    }

    [Fact]
    public void Scan_ValueAtTheStartOfTheSegment_HasNoTextBefore()
    {
        FindingContext context = ContextOf($"{Phone} gọi ngay nhé");

        Assert.Equal(string.Empty, context.Before);
        Assert.Equal("gọi ngay nhé", context.After);
        Assert.False(context.CutBefore);
        Assert.False(context.CutAfter);
    }

    [Fact]
    public void Scan_ValueAtTheEndOfTheSegment_HasNoTextAfter()
    {
        FindingContext context = ContextOf($"gọi ngay cho {Phone}");

        Assert.Equal("gọi ngay cho", context.Before);
        Assert.Equal(string.Empty, context.After);
        Assert.False(context.CutBefore);
        Assert.False(context.CutAfter);
    }

    [Fact]
    public void Scan_ValueAloneInTheSegment_HasEmptyContext()
    {
        FindingContext context = ContextOf($"  {Phone}  ");

        Assert.Equal(string.Empty, context.Before);
        Assert.Equal(string.Empty, context.After);
        Assert.False(context.CutBefore);
        Assert.False(context.CutAfter);
    }

    [Fact]
    public void Scan_ShortTextAround_IsKeptWhole()
    {
        FindingContext context = ContextOf($"Chị Hà - {Phone}, email riêng");

        Assert.Equal("Chị Hà -", context.Before);
        Assert.Equal(", email riêng", context.After);
    }

    [Fact]
    public void Scan_LongTextBeforeAndAfter_IsCutAtAWordBoundaryInsideTheWindow()
    {
        FindingContext context = ContextOf($"{Words} {Phone} {Words}");

        // The window of 40 characters ends in the middle of a word; the partial word is left out.
        Assert.Equal("abcde abcde abcde abcde abcde abcde", context.Before);
        Assert.Equal("abcde abcde abcde abcde abcde abcde", context.After);
        Assert.True(context.CutBefore);
        Assert.True(context.CutAfter);
        Assert.True(context.Before.Length <= FindingContextBuilder.WindowLength);
        Assert.True(context.After.Length <= FindingContextBuilder.WindowLength);
    }

    [Fact]
    public void Scan_CutOnAWordBoundary_KeepsTheWholeWindow()
    {
        // 20 words of three characters: the window of 40 characters starts right after a space.
        string words = string.Join(' ', Enumerable.Range(1, 20).Select(index => $"w{index:D2}"));

        FindingContext context = ContextOf($"{words} {Phone} {words}");

        Assert.Equal("w11 w12 w13 w14 w15 w16 w17 w18 w19 w20", context.Before);
        Assert.Equal("w01 w02 w03 w04 w05 w06 w07 w08 w09 w10", context.After);
        Assert.True(context.CutBefore);
        Assert.True(context.CutAfter);
    }

    [Fact]
    public void Scan_LongWordWithoutAnyBoundary_IsCutAtTheWindow()
    {
        string run = new('x', 100);

        FindingContext context = ContextOf($"{run} {Phone} {run}");

        // The window holds the space next to the value and 39 letters of the long word.
        Assert.Equal(new string('x', 39), context.Before);
        Assert.Equal(new string('x', 39), context.After);
        Assert.True(context.CutBefore);
        Assert.True(context.CutAfter);
    }

    [Fact]
    public void Scan_LineBreaksAndTabs_BecomeOneSpace()
    {
        FindingContext context = ContextOf($"dòng một\r\n\tdòng hai\n{Phone}\ta\r\nb\t\tc\n\n");

        Assert.Equal("dòng một dòng hai", context.Before);
        Assert.Equal("a b c", context.After);
        Assert.False(context.CutBefore);
        Assert.False(context.CutAfter);
    }

    [Fact]
    public void Scan_SpacesInsideTheContext_AreNotCollapsed()
    {
        FindingContext context = ContextOf($"a  b {Phone} c   d");

        Assert.Equal("a  b", context.Before);
        Assert.Equal("c   d", context.After);
    }

    [Fact]
    public void Scan_TwoFindingsInOneSegment_EachHasItsOwnContext()
    {
        var scanner = new Scanner(PipelineTestData.Default());

        IReadOnlyList<Finding> findings = scanner.Scan(PipelineTestData.Segment($"gọi {Phone} hoặc 0987654321 nhé")).Findings;

        Assert.Equal(2, findings.Count);
        Assert.Equal(("gọi", "hoặc 0987654321 nhé"), (findings[0].Context!.Before, findings[0].Context!.After));
        Assert.Equal(($"gọi {Phone} hoặc", "nhé"), (findings[1].Context!.Before, findings[1].Context!.After));
    }

    [Fact]
    public void Scan_AllowedFinding_AlsoHasContext()
    {
        var scanner = new Scanner(PipelineTestData.MockupProfile());

        Finding allowed = Assert.Single(scanner.Scan(PipelineTestData.Segment("tổng đài 1900 6868 nhé")).Allowed);

        Assert.Equal("tổng đài", allowed.Context!.Before);
        Assert.Equal("nhé", allowed.Context.After);
    }

    [Fact]
    public void Scan_Finding_KeepsEvidenceAndPlaceAndStaysOutOfToString()
    {
        var scanner = new Scanner(PipelineTestData.Default());

        Finding finding = Assert.Single(scanner.Scan(PipelineTestData.Segment($"SĐT bí mật: {Phone}")).Findings);

        Assert.Equal(FindingEvidence.Format | FindingEvidence.ContextKeyword, finding.Evidence);
        Assert.Equal(12, finding.Start);
        Assert.DoesNotContain("bí mật", finding.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void Scan_FindingThatSwallowsAnother_GetsTheContextOfTheLongerSpan()
    {
        // A keyword rule covers the phone number and the words in front of it, so the longer span wins.
        Profile profile = PipelineTestData.WithRules([PipelineTestData.Keywords("kw", RedactionMethod.MaskAll, "KW", "Ông A 0912345678")]);
        var scanner = new Scanner(profile);

        Finding merged = Assert.Single(scanner.Scan(PipelineTestData.Segment("Gặp Ông A 0912345678 ngay")).Findings);

        Assert.Equal("Gặp", merged.Context!.Before);
        Assert.Equal("ngay", merged.Context.After);
    }

    [Fact]
    public void Context_Builder_ClampsAnOutOfRangeSpan()
    {
        FindingContext context = FindingContextBuilder.Create("abc", 10, 5);

        Assert.Equal("abc", context.Before);
        Assert.Equal(string.Empty, context.After);
    }
}
