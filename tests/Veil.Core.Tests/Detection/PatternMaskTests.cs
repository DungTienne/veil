using System.Text.RegularExpressions;
using Veil.Core.Detection;
using Xunit;

namespace Veil.Core.Tests.Detection;

public sealed class PatternMaskTests
{
    private static bool IsMatch(string mask, string text) =>
        Regex.IsMatch(text, PatternMask.ToRegex(mask), RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    [Theory]
    [InlineData("KH-####", "KH-1234")]
    [InlineData("KH-####", "kh-1234")]
    [InlineData("AA-###", "AB-123")]
    [InlineData("AA-###", "Đà-123")]
    [InlineData("A###", "Ế123")]
    [InlineData("X-*", "X-7")]
    [InlineData("X-*", "X-b")]
    [InlineData("X-*", "X-ế")]
    [InlineData("KH ####", "KH    1234")]
    [InlineData("KH ####", "KH 1234")]
    [InlineData("(###)", "(123)")]
    [InlineData("###.###", "123.456")]
    [InlineData("  KH-##  ", "KH-12")]
    public void ToRegex_Matches(string mask, string text)
    {
        Assert.True(IsMatch(mask, text));
    }

    [Theory]
    [InlineData("KH-####", "KH-123")]
    [InlineData("KH-####", "KH-12345")]
    [InlineData("KH-####", "XKH-1234")]
    [InlineData("KH-####", "KH-12a4")]
    [InlineData("AA-###", "A1-123")]
    [InlineData("###", "12")]
    [InlineData("X-*", "X--")]
    [InlineData("###.###", "123x456")]
    [InlineData("KH ####", "KH1234")]
    public void ToRegex_DoesNotMatch(string mask, string text)
    {
        Assert.False(IsMatch(mask, text));
    }

    [Theory]
    [InlineData("(###)", "x(123)y")]
    [InlineData("-###", "a-123")]
    public void ToRegex_EdgeThatIsASymbol_NeedsNoBoundary(string mask, string text)
    {
        Assert.True(IsMatch(mask, text));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void ToRegex_BlankMask_ReturnsEmpty(string mask)
    {
        Assert.Equal(string.Empty, PatternMask.ToRegex(mask));
    }

    [Fact]
    public void ToRegex_DecomposedMask_IsComposed()
    {
        Assert.True(IsMatch("Mã-ê-##", "Mã-ê-12"));
    }

    [Fact]
    public void ToRegex_Null_Throws()
    {
        Assert.Throws<ArgumentNullException>(() => PatternMask.ToRegex(null!));
    }
}
