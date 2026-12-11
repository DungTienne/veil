using System.Globalization;
using System.Text;

namespace Veil.Core.Detection;

/// <summary>Text helpers shared by detectors.</summary>
internal static class TextNormalizer
{
    private const int StackLimit = 256;

    /// <summary>
    /// Folds text for keyword comparison: lower case, diacritics removed, <c>đ</c> becomes <c>d</c>.
    /// </summary>
    /// <param name="text">The text to fold.</param>
    /// <returns>The folded text; never longer than the input after decomposition.</returns>
    public static string Fold(ReadOnlySpan<char> text)
    {
        if (text.IsEmpty)
        {
            return string.Empty;
        }

        if (Ascii.IsValid(text))
        {
            Span<char> lower = text.Length <= StackLimit ? stackalloc char[text.Length] : new char[text.Length];
            text.ToLowerInvariant(lower);
            return new string(lower);
        }

        string decomposed;
        try
        {
            decomposed = text.ToString().Normalize(NormalizationForm.FormD);
        }
        catch (ArgumentException)
        {
            // Document text can contain lone surrogates, which Normalize rejects. Replace them and try again.
            decomposed = ReplaceLoneSurrogates(text).Normalize(NormalizationForm.FormD);
        }

        Span<char> buffer = decomposed.Length <= StackLimit ? stackalloc char[decomposed.Length] : new char[decomposed.Length];
        int length = 0;
        foreach (char ch in decomposed)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(ch) == UnicodeCategory.NonSpacingMark)
            {
                continue;
            }

            // 'đ' has no canonical decomposition, so it must be mapped by hand.
            buffer[length++] = ch is 'đ' or 'Đ' ? 'd' : char.ToLowerInvariant(ch);
        }

        return new string(buffer[..length]);
    }

    internal static string ReplaceLoneSurrogates(ReadOnlySpan<char> text)
    {
        var result = new char[text.Length];
        for (int i = 0; i < text.Length; i++)
        {
            char ch = text[i];
            if (char.IsHighSurrogate(ch) && i + 1 < text.Length && char.IsLowSurrogate(text[i + 1]))
            {
                result[i] = ch;
                i++;
                result[i] = text[i];
            }
            else
            {
                result[i] = char.IsSurrogate(ch) ? '�' : ch;
            }
        }

        return new string(result);
    }
}
