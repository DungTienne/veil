using Veil.Core.Detection;
using Xunit;

namespace Veil.Core.Tests.Detection;

public sealed class TextNormalizerTests
{
    [Theory]
    [InlineData("Điện Thoại", "dien thoai")]
    [InlineData("SĐT", "sdt")]
    [InlineData("đt", "dt")]
    [InlineData("Chứng minh nhân dân", "chung minh nhan dan")]
    [InlineData("LIÊN HỆ", "lien he")]
    [InlineData("Hotline", "hotline")]
    [InlineData("", "")]
    public void Fold_Text_RemovesDiacriticsAndCase(string input, string expected)
    {
        Assert.Equal(expected, TextNormalizer.Fold(input));
    }

    [Fact]
    public void Fold_DecomposedInput_GivesSameResultAsComposed()
    {
        var composed = "Điện thoại";
        var decomposed = composed.Normalize(System.Text.NormalizationForm.FormD);

        Assert.Equal(TextNormalizer.Fold(composed), TextNormalizer.Fold(decomposed));
    }

    [Fact]
    public void Fold_LongText_IsFolded()
    {
        var input = new string('Ế', 1000);

        Assert.Equal(new string('e', 1000), TextNormalizer.Fold(input));
    }

    [Fact]
    public void Fold_LongAsciiText_IsLowercased()
    {
        Assert.Equal(new string('a', 1000), TextNormalizer.Fold(new string('A', 1000)));
    }

    [Fact]
    public void Fold_LoneSurrogate_DoesNotThrow()
    {
        var result = TextNormalizer.Fold("Điện\uD800 thoại");

        Assert.Contains("thoai", result);
        Assert.StartsWith("dien", result, StringComparison.Ordinal);
    }
}
