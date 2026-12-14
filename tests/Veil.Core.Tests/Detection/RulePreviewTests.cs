using Veil.Core.Detection;
using Veil.Core.Model;
using Xunit;

namespace Veil.Core.Tests.Detection;

public sealed class RulePreviewTests
{
    private static readonly RedactionOptions _mask = new(RedactionMethod.MaskAll);

    private static string[] Matched(RulePreviewResult result, string text) =>
        [.. result.Matches.Select(match => text.Substring(match.Start, match.Length))];

    [Fact]
    public void Find_KeywordOnMultiLineCrlfText_ReturnsOffsetsInOriginalText()
    {
        const string Text = "Công ty A\r\nLiên hệ Công ty B\r\n\r\nkhông có\r\nCÔNG TY A";
        var rule = new KeywordRule("custom.kw", "Công ty", true, _mask, ["Công ty A", "Công ty B"]);

        RulePreviewResult result = RulePreview.Find(rule, Text, TestContext.Current.CancellationToken);

        Assert.Equal(CustomRuleError.None, result.Error);
        Assert.False(result.TimedOut);
        Assert.Equal(["Công ty A", "Công ty B", "CÔNG TY A"], Matched(result, Text));
        Assert.Equal(0, result.Matches[0].Start);
        Assert.Equal(Text.IndexOf("Công ty B", StringComparison.Ordinal), result.Matches[1].Start);
    }

    [Theory]
    [InlineData("a\nSecret\nb", "\n")]
    [InlineData("a\rSecret\rb", "\r")]
    [InlineData("a\r\nSecret\r\nb", "\r\n")]
    public void Find_AnyLineBreak_MapsOffsetsBackToWholeText(string text, string lineBreak)
    {
        var rule = new KeywordRule("custom.kw", "Secret", true, _mask, ["secret"]);

        RulePreviewResult result = RulePreview.Find(rule, text, TestContext.Current.CancellationToken);

        PreviewMatch match = Assert.Single(result.Matches);
        Assert.Equal(1 + lineBreak.Length, match.Start);
        Assert.Equal("Secret", text.Substring(match.Start, match.Length));
    }

    [Fact]
    public void Find_KeywordCaseSensitive_IgnoresOtherCase()
    {
        const string Text = "Abc abc";
        var rule = new KeywordRule("custom.kw", "Abc", true, _mask, ["abc"], CaseSensitive: true);

        PreviewMatch match = Assert.Single(RulePreview.Find(rule, Text, TestContext.Current.CancellationToken).Matches);

        Assert.Equal(4, match.Start);
    }

    [Fact]
    public void Find_PatternMask_ReturnsMatchesOnEachLine()
    {
        const string Text = "Mã: AB-123 và\r\nAB-456";
        var rule = new PatternRule("custom.mask", "Mã", true, _mask, "AB-###", IsRegex: false);

        RulePreviewResult result = RulePreview.Find(rule, Text, TestContext.Current.CancellationToken);

        Assert.Equal(["AB-123", "AB-456"], Matched(result, Text));
    }

    [Fact]
    public void Find_Regex_ReturnsMatchesWithOffsets()
    {
        const string Text = "x\r\nĐơn HD-0012 và HD-0099\ny HD-1";
        var rule = new PatternRule("custom.re", "Đơn", true, _mask, @"HD-\d{4}", IsRegex: true);

        RulePreviewResult result = RulePreview.Find(rule, Text, TestContext.Current.CancellationToken);

        Assert.Equal(["HD-0012", "HD-0099"], Matched(result, Text));
        Assert.Equal(Text.IndexOf("HD-0012", StringComparison.Ordinal), result.Matches[0].Start);
    }

    [Fact]
    public void Find_Label_ReturnsOnlyTheValueAfterTheLabel()
    {
        const string Text = "Tiêu đề\r\nHọ tên: Nguyễn Văn An\r\nGhi chú: không";
        var rule = new LabelRule("custom.label", "Họ tên", true, _mask, ["Họ tên"], LabelValueEnd.EndOfLine);

        RulePreviewResult result = RulePreview.Find(rule, Text, TestContext.Current.CancellationToken);

        Assert.Equal(["Nguyễn Văn An"], Matched(result, Text));
    }

    [Fact]
    public void Find_DisabledRule_IsStillPreviewed()
    {
        var rule = new KeywordRule("custom.kw", "Tắt", false, _mask, ["abc"]);

        Assert.Single(RulePreview.Find(rule, "abc", TestContext.Current.CancellationToken).Matches);
    }

    [Fact]
    public void Find_EmptyText_ReturnsNoMatches()
    {
        var rule = new KeywordRule("custom.kw", "Abc", true, _mask, ["abc"]);

        RulePreviewResult result = RulePreview.Find(rule, string.Empty, TestContext.Current.CancellationToken);

        Assert.Empty(result.Matches);
        Assert.Equal(CustomRuleError.None, result.Error);
    }

    public static TheoryData<Rule, CustomRuleError> InvalidRules => new()
    {
        { new KeywordRule("custom.a", "A", true, _mask, [" ", string.Empty]), CustomRuleError.NoValues },
        { new PatternRule("custom.b", "B", true, _mask, " ", IsRegex: true), CustomRuleError.EmptyPattern },
        { new PatternRule("custom.c", "C", true, _mask, "(", IsRegex: true), CustomRuleError.InvalidRegex },
        { new LabelRule("custom.d", "D", true, _mask, [], LabelValueEnd.EndOfLine), CustomRuleError.NoLabels },
        { new LabelRule("custom.e", "E", true, _mask, ["Tên"], LabelValueEnd.WordCount, WordCount: 0), CustomRuleError.InvalidWordCount },
    };

    [Theory]
    [MemberData(nameof(InvalidRules))]
    public void Find_InvalidRule_ReturnsErrorAndNoMatches(Rule rule, CustomRuleError expected)
    {
        RulePreviewResult result = RulePreview.Find(rule, "Tên: abc (", TestContext.Current.CancellationToken);

        Assert.Equal(expected, result.Error);
        Assert.Empty(result.Matches);
        Assert.False(result.TimedOut);
    }

    public static TheoryData<Rule> TableOnlyRules => new()
    {
        new ColumnRule("custom.col", "Cột", true, _mask, "Tên"),
        new RowConditionRule("custom.row", "Dòng", true, _mask, "Loại", "VIP"),
        new BuiltInRule("builtin.phone", "SĐT", true, _mask, FindingKind.Phone),
    };

    [Theory]
    [MemberData(nameof(TableOnlyRules))]
    public void Find_TableOnlyOrBuiltInRule_ReturnsEmptyWithoutError(Rule rule)
    {
        RulePreviewResult result = RulePreview.Find(rule, "Tên VIP 0912345678", TestContext.Current.CancellationToken);

        Assert.Empty(result.Matches);
        Assert.Equal(CustomRuleError.None, result.Error);
        Assert.False(result.TimedOut);
    }

    [Fact]
    public void Find_CatastrophicRegex_SetsTimedOut()
    {
        string text = new string('a', 40) + "b";
        var rule = new PatternRule("custom.slow", "Chậm", true, _mask, "(a+)+$", IsRegex: true);

        RulePreviewResult result = RulePreview.Find(rule, text, TimeSpan.FromMilliseconds(1), TestContext.Current.CancellationToken);

        Assert.True(result.TimedOut);
        Assert.Equal(CustomRuleError.None, result.Error);
    }

    [Fact]
    public void Find_CancelledToken_Throws()
    {
        var rule = new KeywordRule("custom.kw", "Abc", true, _mask, ["abc"]);
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        Assert.Throws<OperationCanceledException>(() => RulePreview.Find(rule, "abc", ct: cts.Token));
    }

    [Fact]
    public void PreviewMatch_ToString_ContainsOffsetsOnly()
    {
        string text = new PreviewMatch(3, 5).ToString();

        Assert.Contains("3", text, StringComparison.Ordinal);
        Assert.Contains("5", text, StringComparison.Ordinal);
    }
}
