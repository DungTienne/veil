using Veil.Core.Detection;
using Xunit;

namespace Veil.Core.Tests.Detection;

public sealed class ComposedTextTests
{
    // "Nguyễn Văn An" with every accent stored as a base letter plus loose diacritics.
    private const string Decomposed = "Nguyễn Văn An";
    private const string Composed = "Nguyễn Văn An";

    [Theory]
    [InlineData("")]
    [InlineData("plain ascii 0912")]
    [InlineData("Nguyễn Văn An")]
    public void From_AlreadyComposed_IsIdentity(string text)
    {
        var composed = ComposedText.From(text);

        Assert.True(composed.IsIdentity);
        Assert.Same(text, composed.Text);
        Assert.Same(text, composed.Original);
        Assert.Equal((2, 3), composed.MapSpan(2, 3));
    }

    [Fact]
    public void From_Decomposed_ComposesText()
    {
        var composed = ComposedText.From(Decomposed);

        Assert.False(composed.IsIdentity);
        Assert.Equal(Composed, composed.Text);
        Assert.Equal(Decomposed, composed.Original);
    }

    [Fact]
    public void MapSpan_Decomposed_ReturnsOriginalOffsets()
    {
        var composed = ComposedText.From(Decomposed);

        // "Văn" is composed [7, 10) and original [9, 13) because ễ and ă carry loose diacritics.
        (int start, int length) = composed.MapSpan(Composed.IndexOf("Văn", StringComparison.Ordinal), 3);

        Assert.Equal("Văn", Decomposed.Substring(start, length));
    }

    [Fact]
    public void MapSpan_WholeText_CoversWholeOriginal()
    {
        var composed = ComposedText.From(Decomposed);

        Assert.Equal((0, Decomposed.Length), composed.MapSpan(0, composed.Text.Length));
    }

    [Fact]
    public void MapSpan_SpanEndingOnAccentedLetter_IncludesItsDiacritics()
    {
        var composed = ComposedText.From(Decomposed);

        (int start, int length) = composed.MapSpan(0, 6);

        Assert.Equal("Nguyễn", Decomposed.Substring(start, length));
    }

    [Fact]
    public void MapSpan_ZeroLengthOrPastEnd_ReturnsEmptySpan()
    {
        var composed = ComposedText.From(Decomposed);

        Assert.Equal(0, composed.MapSpan(4, 0).Length);
        Assert.Equal((Decomposed.Length, 0), composed.MapSpan(composed.Text.Length, 1));
    }

    [Fact]
    public void MapSpan_LengthPastEnd_IsClamped()
    {
        var composed = ComposedText.From(Decomposed);

        (int start, int length) = composed.MapSpan(composed.Text.Length - 2, 50);

        Assert.Equal(Decomposed.Length, start + length);
    }

    [Fact]
    public void From_MarkThatCannotCompose_KeepsBothCharsAndMapsWholeElement()
    {
        // "x" + combining circumflex has no precomposed form, so the text element stays two chars.
        var composed = ComposedText.From("ab x̂ ê");

        Assert.Equal("ab x̂ ê", composed.Text);
        Assert.Equal((3, 2), composed.MapSpan(3, 1));
    }

    [Fact]
    public void From_LoneSurrogate_DoesNotThrowAndKeepsOffsets()
    {
        string text = "Họ tên \uD800 An";

        var composed = ComposedText.From(text);

        Assert.Equal(text.Length, composed.Text.Length);
        Assert.Equal('�', composed.Text[text.IndexOf('\uD800')]);
        Assert.Equal((8, 2), composed.MapSpan(8, 2));
    }

    [Fact]
    public void From_LoneSurrogateInDecomposedText_StillComposes()
    {
        var composed = ComposedText.From("ê \uDC00 ê");

        Assert.Equal("ê � ê", composed.Text);
        (int start, int length) = composed.MapSpan(4, 1);
        Assert.Equal("ê", composed.Original.Substring(start, length));
    }

    [Fact]
    public void From_ValidSurrogatePair_IsKept()
    {
        string text = "a \U0001F600 b";

        var composed = ComposedText.From(text);

        Assert.Equal(text, composed.Text);
    }

    [Fact]
    public void From_NonCharacter_DoesNotThrow()
    {
        var composed = ComposedText.From("abc ￿ d̂");

        Assert.NotEmpty(composed.Text);
    }

    [Fact]
    public void From_Null_Throws()
    {
        Assert.Throws<ArgumentNullException>(() => ComposedText.From(null!));
    }

    [Fact]
    public void ComposeLiteral_Decomposed_ReturnsComposed()
    {
        Assert.Equal(Composed, ComposedText.ComposeLiteral(Decomposed));
    }

    [Theory]
    [InlineData("")]
    [InlineData("ascii")]
    [InlineData("Nguyễn")]
    public void ComposeLiteral_AlreadyComposed_ReturnsSameText(string value)
    {
        Assert.Same(value, ComposedText.ComposeLiteral(value));
    }

    [Fact]
    public void ComposeLiteral_LoneSurrogate_DoesNotThrow()
    {
        Assert.Equal("a�b", ComposedText.ComposeLiteral("a\uD800b"));
    }

    [Fact]
    public void ComposeLiteral_Null_Throws()
    {
        Assert.Throws<ArgumentNullException>(() => ComposedText.ComposeLiteral(null!));
    }
}
