using Veil.App.Resources;
using Veil.App.ViewModels;
using Veil.App.ViewModels.Rules;
using Veil.Core.Detection;
using Veil.Core.Model;
using Xunit;

namespace Veil.App.Tests.ViewModels.Rules;

public sealed class CustomRuleRowViewModelTests
{
    private static CustomRuleRowViewModel RowOf(Rule rule)
    {
        var harness = new RulesHarness(RulesHarness.DefaultWith(rule));
        return harness.CustomRow(rule.Id);
    }

    [Fact]
    public void Keywords_UpToTwo_AreJoined()
    {
        CustomRuleRowViewModel row = RowOf(RulesHarness.Keyword("c1", "Tên KH", "Công ty A", "Công ty B"));

        Assert.Equal("Công ty A, Công ty B", row.Condition);
        Assert.False(row.IsConditionMono);
        Assert.Equal(CustomRuleType.Keyword, row.Type);
        Assert.Equal("text_t", row.TypeIconName);
        Assert.Equal(Strings.Rules_Type_Keyword_Text, row.TypeText);
    }

    [Fact]
    public void Keywords_MoreThanTwo_ShowsFirstTwoAndCount()
    {
        string[] values = [.. Enumerable.Range(1, 10).Select(number => $"KH {number}")];

        CustomRuleRowViewModel row = RowOf(RulesHarness.Keyword("c1", "Tên KH", values));

        Assert.Equal("KH 1, KH 2, +8", row.Condition);
    }

    [Fact]
    public void Pattern_ShowsPatternTextInMono()
    {
        CustomRuleRowViewModel row = RowOf(RulesHarness.Pattern("c1", "Mã KH", "KH-####"));

        Assert.Equal("KH-####", row.Condition);
        Assert.True(row.IsConditionMono);
        Assert.Equal("slash_forward", row.TypeIconName);
    }

    [Fact]
    public void Column_ShowsHeaderCondition()
    {
        CustomRuleRowViewModel row = RowOf(RulesHarness.Column("c1", "Cột địa chỉ", "Địa chỉ"));

        Assert.Equal("Tiêu đề cột chứa \"Địa chỉ\"", row.Condition);
        Assert.Equal("table", row.TypeIconName);
    }

    [Fact]
    public void RowCondition_ShowsColumnAndValue_AndRemoveReadsAsWholeRow()
    {
        CustomRuleRowViewModel row = RowOf(RulesHarness.Row("c1", "Dòng nội bộ", "Phân loại", "Nội bộ"));

        Assert.Equal("Cột \"Phân loại\" = \"Nội bộ\"", row.Condition);
        Assert.Equal(Strings.Rules_Method_RemoveRow_Name, row.MethodText);
        Assert.False(row.IsEnabled);
        Assert.Equal("filter", row.TypeIconName);
    }

    [Fact]
    public void Label_JoinsLabels()
    {
        CustomRuleRowViewModel row = RowOf(RulesHarness.Label("c1", "Người liên hệ", "Người liên hệ:", "Đầu mối:"));

        Assert.Equal("Người liên hệ:, Đầu mối:", row.Condition);
        Assert.Equal("tag", row.TypeIconName);
    }

    [Theory]
    [InlineData(RedactionMethod.Pseudonym, "KHACH_HANG", "Mã giả nhất quán [KHACH_HANG_001]")]
    [InlineData(RedactionMethod.Label, "MA_KH", "Thay bằng nhãn [MA_KH]")]
    [InlineData(RedactionMethod.Label, null, "Thay bằng nhãn [DỮ_LIỆU]")]
    [InlineData(RedactionMethod.Remove, null, "Xóa nội dung")]
    [InlineData(RedactionMethod.MaskAll, null, "Che toàn bộ")]
    [InlineData(RedactionMethod.Fake, null, "Dữ liệu giả")]
    public void MethodText_LabelAndPseudonymShowTheLabel(RedactionMethod method, string? label, string expected)
    {
        var rule = new KeywordRule("c1", "KH", true, new RedactionOptions(method, label), ["A"]);

        Assert.Equal(expected, RowOf(rule).MethodText);
    }

    [Fact]
    public void InvalidRule_ShowsReason()
    {
        CustomRuleRowViewModel invalid = RowOf(RulesHarness.Keyword("c1", "Rỗng"));
        CustomRuleRowViewModel valid = RowOf(RulesHarness.Keyword("c2", "Đủ", "A"));

        Assert.True(invalid.HasInvalidReason);
        Assert.Equal(RuleErrorText.For(CustomRuleError.NoValues), invalid.InvalidReason);
        Assert.False(valid.HasInvalidReason);
        Assert.Null(valid.InvalidReason);
    }

    [Fact]
    public void InvalidRegex_ShowsRegexReason()
    {
        CustomRuleRowViewModel row = RowOf(RulesHarness.Pattern("c1", "Hỏng", "(", isRegex: true));

        Assert.Equal(RuleErrorText.For(CustomRuleError.InvalidRegex), row.InvalidReason);
    }
}
