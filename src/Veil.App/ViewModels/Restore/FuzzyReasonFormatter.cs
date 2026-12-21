using System.Globalization;
using System.Text;
using Veil.App.Resources;

namespace Veil.App.ViewModels.Restore;

/// <summary>
/// Tells in words how an AI bent a code, for the list "Cần xem lại": "Thiếu ngoặc, thiếu dấu". It compares the text the matcher
/// found with the pseudonym it stands for; both are codes, never original values.
/// </summary>
internal static class FuzzyReasonFormatter
{
    /// <summary>Describes the difference between a bent code and its pseudonym.</summary>
    /// <param name="matchedText">The text found in the file, for example <c>[ sdt_001 ]</c>.</param>
    /// <param name="pseudonym">The pseudonym it stands for, for example <c>[SĐT_001]</c>.</param>
    /// <returns>A short phrase starting with a capital letter; "Viết lệch" when no known difference is found.</returns>
    public static string Describe(string matchedText, string pseudonym)
    {
        ArgumentNullException.ThrowIfNull(matchedText);
        ArgumentNullException.ThrowIfNull(pseudonym);

        string matched = matchedText.Trim();
        var reasons = new List<string>(4);

        if (!(matched.StartsWith('[') && matched.EndsWith(']')))
        {
            reasons.Add(Strings.Restore_Reason_Brackets_Text);
        }

        if (matched.Any(char.IsWhiteSpace) && !pseudonym.Any(char.IsWhiteSpace))
        {
            reasons.Add(Strings.Restore_Reason_Whitespace_Text);
        }

        (string matchedLetters, string matchedDigits) = Split(matched);
        (string pseudonymLetters, string pseudonymDigits) = Split(pseudonym);
        string matchedPlain = RemoveDiacritics(matchedLetters);
        string pseudonymPlain = RemoveDiacritics(pseudonymLetters);

        if (!matchedLetters.Equals(pseudonymLetters, StringComparison.OrdinalIgnoreCase)
            && matchedPlain.Equals(pseudonymPlain, StringComparison.OrdinalIgnoreCase))
        {
            reasons.Add(Strings.Restore_Reason_Diacritics_Text);
        }

        if (!matchedPlain.Equals(pseudonymPlain, StringComparison.Ordinal)
            && matchedPlain.Equals(pseudonymPlain, StringComparison.OrdinalIgnoreCase))
        {
            reasons.Add(Strings.Restore_Reason_Case_Text);
        }

        if (!Separators(matched).Equals(Separators(pseudonym), StringComparison.Ordinal))
        {
            reasons.Add(Strings.Restore_Reason_Separator_Text);
        }

        if (!matchedDigits.Equals(pseudonymDigits, StringComparison.Ordinal))
        {
            reasons.Add(Strings.Restore_Reason_Zeros_Text);
        }

        if (reasons.Count == 0)
        {
            return Strings.Restore_Reason_Other_Text;
        }

        string joined = string.Join(", ", reasons);
        return string.Concat(joined[0].ToString().ToUpper(CultureInfo.CurrentCulture), joined.AsSpan(1));
    }

    // Splits a code into its letters (and digits inside the label) and the digits of its number, which are the last run of digits.
    private static (string Letters, string Digits) Split(string code)
    {
        var core = new StringBuilder(code.Length);
        foreach (char ch in code)
        {
            if (char.IsLetterOrDigit(ch))
            {
                core.Append(ch);
            }
        }

        int end = core.Length;
        int start = end;
        while (start > 0 && char.IsAsciiDigit(core[start - 1]))
        {
            start--;
        }

        return (core.ToString(0, start), core.ToString(start, end - start));
    }

    // The characters that join the words of the label and the number, for example "_" in [SĐT_001].
    private static string Separators(string code)
    {
        var separators = new StringBuilder(2);
        foreach (char ch in code)
        {
            if (!char.IsLetterOrDigit(ch) && !char.IsWhiteSpace(ch) && ch is not ('[' or ']'))
            {
                separators.Append(ch);
            }
        }

        return separators.ToString();
    }

    private static string RemoveDiacritics(string text)
    {
        string decomposed = text.Normalize(NormalizationForm.FormD);
        var plain = new StringBuilder(decomposed.Length);
        foreach (char ch in decomposed)
        {
            switch (ch)
            {
                case 'đ':
                    plain.Append('d');
                    break;
                case 'Đ':
                    plain.Append('D');
                    break;
                default:
                    if (CharUnicodeInfo.GetUnicodeCategory(ch) != UnicodeCategory.NonSpacingMark)
                    {
                        plain.Append(ch);
                    }

                    break;
            }
        }

        return plain.ToString();
    }
}
