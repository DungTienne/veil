using Veil.Core.Detection;
using Veil.Core.Model;
using Xunit;

namespace Veil.Core.Tests.Detection;

public sealed class CustomRuleValidatorTests
{
    [Fact]
    public void Validate_KeywordRuleWithKeywords_IsValid()
    {
        Assert.Equal(CustomRuleError.None, CustomRuleValidator.Validate(DetectionTestData.Keywords(["", "ABC"])));
    }

    [Theory]
    [InlineData("")]
    [InlineData("  |\t")]
    public void Validate_KeywordRuleWithBlankKeywords_ReturnsNoValues(string values)
    {
        Assert.Equal(CustomRuleError.NoValues, CustomRuleValidator.Validate(DetectionTestData.Keywords(values.Split('|'))));
    }

    [Fact]
    public void Validate_KeywordRuleWithEmptyList_ReturnsNoValues()
    {
        Assert.Equal(CustomRuleError.NoValues, CustomRuleValidator.Validate(DetectionTestData.Keywords([])));
    }

    [Fact]
    public void Validate_LabelRuleWithEmptyList_ReturnsNoLabels()
    {
        Assert.Equal(CustomRuleError.NoLabels, CustomRuleValidator.Validate(DetectionTestData.Labels([])));
    }

    [Fact]
    public void Validate_KeywordRuleWithNullList_ReturnsNoValues()
    {
        var rule = DetectionTestData.Keywords(["x"]) with { Values = null! };

        Assert.Equal(CustomRuleError.NoValues, CustomRuleValidator.Validate(rule));
    }

    [Theory]
    [InlineData("KH-####", false)]
    [InlineData(@"\d{4}", true)]
    [InlineData("(?i)abc", true)]
    [InlineData("(unclosed", false)]
    public void Validate_ValidPattern_ReturnsNone(string pattern, bool isRegex)
    {
        Assert.Equal(CustomRuleError.None, CustomRuleValidator.Validate(DetectionTestData.Pattern(pattern, isRegex)));
    }

    [Theory]
    [InlineData("", false)]
    [InlineData("   ", false)]
    [InlineData("", true)]
    public void Validate_BlankPattern_ReturnsEmptyPattern(string pattern, bool isRegex)
    {
        Assert.Equal(CustomRuleError.EmptyPattern, CustomRuleValidator.Validate(DetectionTestData.Pattern(pattern, isRegex)));
    }

    [Theory]
    [InlineData("(unclosed")]
    [InlineData("[a-")]
    [InlineData("*abc")]
    [InlineData(@"\")]
    [InlineData("(?<n>a)(?<n")]
    public void Validate_BrokenRegex_ReturnsInvalidRegex(string pattern)
    {
        Assert.Equal(CustomRuleError.InvalidRegex, CustomRuleValidator.Validate(DetectionTestData.Pattern(pattern, isRegex: true)));
    }

    [Fact]
    public void Validate_LabelRuleWithLabels_IsValid()
    {
        Assert.Equal(CustomRuleError.None, CustomRuleValidator.Validate(DetectionTestData.Labels(["Họ tên:"])));
    }

    [Theory]
    [InlineData("")]
    [InlineData(" | :")]
    public void Validate_LabelRuleWithBlankLabels_ReturnsNoLabels(string labels)
    {
        Assert.Equal(CustomRuleError.NoLabels, CustomRuleValidator.Validate(DetectionTestData.Labels(labels.Split('|'))));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-3)]
    public void Validate_WordCountBelowOne_ReturnsInvalidWordCount(int wordCount)
    {
        var rule = DetectionTestData.Labels(["Tên"], LabelValueEnd.WordCount, wordCount);

        Assert.Equal(CustomRuleError.InvalidWordCount, CustomRuleValidator.Validate(rule));
    }

    [Theory]
    [InlineData(LabelValueEnd.EndOfLine)]
    [InlineData(LabelValueEnd.Punctuation)]
    public void Validate_WordCountBelowOneButNotUsed_IsValid(LabelValueEnd end)
    {
        Assert.Equal(CustomRuleError.None, CustomRuleValidator.Validate(DetectionTestData.Labels(["Tên"], end, 0)));
    }

    [Fact]
    public void Validate_ColumnRuleWithHeader_IsValid()
    {
        Assert.Equal(CustomRuleError.None, CustomRuleValidator.Validate(DetectionTestData.Column("Địa chỉ")));
    }

    [Theory]
    [InlineData("")]
    [InlineData("  \t")]
    public void Validate_ColumnRuleWithBlankHeader_ReturnsNoColumnHeader(string header)
    {
        Assert.Equal(CustomRuleError.NoColumnHeader, CustomRuleValidator.Validate(DetectionTestData.Column(header)));
    }

    [Fact]
    public void Validate_ColumnRuleWithNullHeader_ReturnsNoColumnHeader()
    {
        var rule = DetectionTestData.Column("x") with { HeaderContains = null! };

        Assert.Equal(CustomRuleError.NoColumnHeader, CustomRuleValidator.Validate(rule));
    }

    [Fact]
    public void Validate_RowConditionRuleWithHeaderAndValue_IsValid()
    {
        Assert.Equal(CustomRuleError.None, CustomRuleValidator.Validate(DetectionTestData.RowCondition("Phân loại", "Nội bộ")));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Validate_RowConditionRuleWithBlankHeader_ReturnsNoColumnHeader(string header)
    {
        Assert.Equal(CustomRuleError.NoColumnHeader, CustomRuleValidator.Validate(DetectionTestData.RowCondition(header, "Nội bộ")));
    }

    [Theory]
    [InlineData("")]
    [InlineData("  \t")]
    public void Validate_RowConditionRuleWithBlankValue_ReturnsNoConditionValue(string value)
    {
        Assert.Equal(CustomRuleError.NoConditionValue, CustomRuleValidator.Validate(DetectionTestData.RowCondition("Phân loại", value)));
    }

    [Fact]
    public void Validate_RowConditionRuleWithBlankHeaderAndValue_ReportsTheHeaderFirst()
    {
        Assert.Equal(CustomRuleError.NoColumnHeader, CustomRuleValidator.Validate(DetectionTestData.RowCondition("", "")));
    }

    [Fact]
    public void Validate_RowConditionRuleWithNullValue_ReturnsNoConditionValue()
    {
        var rule = DetectionTestData.RowCondition("Phân loại", "x") with { Value = null! };

        Assert.Equal(CustomRuleError.NoConditionValue, CustomRuleValidator.Validate(rule));
    }

    [Fact]
    public void Validate_OtherRuleKinds_ReturnNone()
    {
        Assert.Equal(CustomRuleError.None, CustomRuleValidator.Validate(DetectionTestData.Rule(FindingKind.Phone)));
    }

    [Fact]
    public void Validate_NullRule_Throws()
    {
        Assert.Throws<ArgumentNullException>(() => CustomRuleValidator.Validate(null!));
    }
}
