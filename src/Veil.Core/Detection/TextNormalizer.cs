using System.Globalization;
using System.Text;

namespace Veil.Core.Detection;

/// <summary>Text helpers shared by detectors.</summary>
internal static class TextNormalizer
{
    private const int StackLimit = 256;

    // Folding a char needs a Unicode normalization, so the result for the chars of Latin, Greek and Cyrillic text (below U+2000,
    // which includes every Vietnamese letter) is worked out once per char and kept. Entries are filled on first use.
    private const int FoldTableLength = 0x2000;
    private const char Unknown = '\0';
    private const char Dropped = '\uFFFE';
    private const char NeedsNormalization = '\uFFFF';

    private static readonly char[] _foldTable = new char[FoldTableLength];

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

        Span<char> folded = text.Length <= StackLimit ? stackalloc char[text.Length] : new char[text.Length];
        if (TryFold(text, folded, out int foldedLength))
        {
            return new string(folded[..foldedLength]);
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

    /// <summary>
    /// Folds text the same way as <see cref="Fold"/> without allocating, for text made only of chars that have a one-to-one fold
    /// (every letter of Latin, Greek and Cyrillic text, with or without loose diacritics).
    /// </summary>
    /// <param name="text">The text to fold.</param>
    /// <param name="destination">Receives the folded text; must be at least as long as <paramref name="text"/>.</param>
    /// <param name="length">The length of the folded text in <paramref name="destination"/>.</param>
    /// <returns><see langword="false"/> when the text needs a full normalization (use <see cref="Fold"/>).</returns>
    public static bool TryFold(ReadOnlySpan<char> text, Span<char> destination, out int length)
    {
        length = 0;
        if (destination.Length < text.Length)
        {
            return false;
        }

        foreach (char ch in text)
        {
            if (ch < '\u0080')
            {
                destination[length++] = char.ToLowerInvariant(ch);
                continue;
            }

            if (ch >= FoldTableLength)
            {
                return false;
            }

            char folded = _foldTable[ch];
            if (folded == Unknown)
            {
                folded = FoldChar(ch);
                _foldTable[ch] = folded;
            }

            if (folded == NeedsNormalization)
            {
                return false;
            }

            if (folded != Dropped)
            {
                destination[length++] = folded;
            }
        }

        return true;
    }

    // What a char folds to: one char, nothing (a loose diacritic), or a sign that it has no one-to-one fold.
    private static char FoldChar(char ch)
    {
        string decomposed;
        try
        {
            decomposed = ch.ToString().Normalize(NormalizationForm.FormD);
        }
        catch (ArgumentException)
        {
            return NeedsNormalization;
        }

        char result = Dropped;
        int count = 0;
        foreach (char part in decomposed)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(part) == UnicodeCategory.NonSpacingMark)
            {
                continue;
            }

            result = part is 'đ' or 'Đ' ? 'd' : char.ToLowerInvariant(part);
            count++;
        }

        return count switch
        {
            0 => Dropped,
            1 => result,
            _ => NeedsNormalization,
        };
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
