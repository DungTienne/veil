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

    [Fact]
    public void Fold_EveryCharAlone_GivesSameResultAsFullNormalization()
    {
        for (int code = 0; code <= char.MaxValue; code++)
        {
            string input = ((char)code).ToString();
            string expected;
            try
            {
                expected = ReferenceFold(input);
            }
            catch (ArgumentException)
            {
                // Non-characters cannot be normalized at all, and never could be folded.
                Assert.Throws<ArgumentException>(() => TextNormalizer.Fold(input));
                continue;
            }

            Assert.Equal(expected, TextNormalizer.Fold(input));
        }
    }

    [Fact]
    public void Fold_MixedText_GivesSameResultAsFullNormalization()
    {
        var random = new Random(7);
        string[] pieces =
        [
            "Điện thoại", "SĐT", "ế", "ệ", "Ặ", "a\u0323\u0302", "e\u0301", "ǅ", "Σ", "ΐ", "Ж", "ß", "ﬃ", "①", "–", "…", "\uD83D\uDE00", "x", "0", " ", "/",
            "한", "\u1100\u1161", "\u2126", "\u212B", "\u0958",
        ];
        for (int round = 0; round < 2000; round++)
        {
            string input = string.Concat(Enumerable.Range(0, random.Next(1, 12)).Select(_ => pieces[random.Next(pieces.Length)]));

            Assert.Equal(ReferenceFold(input), TextNormalizer.Fold(input));
        }
    }

    [Theory]
    [InlineData("Điện Thoại")]
    [InlineData("LIÊN HỆ: SĐT")]
    [InlineData("tài khoản")]
    public void TryFold_LatinText_GivesSameResultAsFold(string input)
    {
        Span<char> buffer = stackalloc char[input.Length];

        Assert.True(TextNormalizer.TryFold(input, buffer, out int length));
        Assert.Equal(TextNormalizer.Fold(input), buffer[..length].ToString());
    }

    [Theory]
    [InlineData("한국")] // Hangul syllables decompose into several letters
    [InlineData("a\uD800b")] // Lone surrogate
    [InlineData("😀")]
    public void TryFold_TextThatNeedsNormalization_ReturnsFalse(string input)
    {
        Span<char> buffer = stackalloc char[input.Length];

        Assert.False(TextNormalizer.TryFold(input, buffer, out _));
    }

    [Fact]
    public void TryFold_DestinationTooShort_ReturnsFalse()
    {
        Span<char> buffer = stackalloc char[2];

        Assert.False(TextNormalizer.TryFold("abc", buffer, out _));
    }

    // The folding as it was before the per-char table: decompose the whole text, drop loose diacritics, lower case.
    private static string ReferenceFold(string text)
    {
        if (text.Length == 0)
        {
            return string.Empty;
        }

        string decomposed;
        try
        {
            decomposed = text.Normalize(System.Text.NormalizationForm.FormD);
        }
        catch (ArgumentException)
        {
            decomposed = TextNormalizer.ReplaceLoneSurrogates(text).Normalize(System.Text.NormalizationForm.FormD);
        }

        var result = new System.Text.StringBuilder();
        foreach (char ch in decomposed)
        {
            if (System.Globalization.CharUnicodeInfo.GetUnicodeCategory(ch) == System.Globalization.UnicodeCategory.NonSpacingMark)
            {
                continue;
            }

            result.Append(ch is 'đ' or 'Đ' ? 'd' : char.ToLowerInvariant(ch));
        }

        return result.ToString();
    }
}
