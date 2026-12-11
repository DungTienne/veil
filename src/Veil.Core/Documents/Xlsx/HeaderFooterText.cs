using System.Text;

namespace Veil.Core.Documents.Xlsx;

/// <summary>
/// Reads and edits the header/footer strings of a worksheet (<c>oddHeader</c> and the like). Such a string is not plain text:
/// it holds codes. <c>&amp;L</c>, <c>&amp;C</c> and <c>&amp;R</c> start the left, center and right section; <c>&amp;B</c>, <c>&amp;I</c>,
/// <c>&amp;U</c>, <c>&amp;E</c>, <c>&amp;S</c>, <c>&amp;X</c>, <c>&amp;Y</c>, <c>&amp;O</c> and <c>&amp;H</c> set the format; <c>&amp;"Name,Style"</c> sets
/// the font; <c>&amp;</c> and up to three digits set the size; <c>&amp;K</c> and six characters (<c>RRGGBB</c>, or the theme form
/// <c>TT+NNN</c>) set the colour; <c>&amp;P</c>, <c>&amp;N</c>, <c>&amp;D</c>, <c>&amp;T</c>, <c>&amp;F</c>, <c>&amp;A</c>, <c>&amp;Z</c> and <c>&amp;G</c> are fields;
/// <c>&amp;&amp;</c> is one literal ampersand. Only the text between the codes is scanned, one section at a time.
/// </summary>
internal static class HeaderFooterText
{
    /// <summary>Number of sections of a header or footer: 0 left, 1 center, 2 right.</summary>
    public const int SectionCount = 3;

    // Text that comes before the first section code belongs to the center section.
    private const int CenterSection = 1;
    private const string FieldCodes = "PNDTFAZG";
    private const string FormatCodes = "BIUESXYOH";
    private const string SectionCodes = "LCR";
    private const int MaxSizeDigits = 3;
    private const int ColourLength = 6;

    private enum TokenKind
    {
        // Text between codes; Raw is the stored form (with && for an ampersand), Plain the visible one.
        Text,

        // An automatic field (page number, date, ...): kept as it is, and it counts as one space in the scanned text.
        Field,

        // Any other code (section, format, font, colour): kept as it is, no text.
        Code,

        // A font size code: kept as it is; it ends with a digit, which matters for the text that follows.
        Size,
    }

    private readonly record struct Token(TokenKind Kind, string Raw, string Plain, int Section);

    /// <summary>The scanned text of each section (left, center, right) of a header or footer string; empty when a section has none.</summary>
    /// <param name="raw">The stored string, with its codes.</param>
    public static string[] GetSectionTexts(string? raw)
    {
        var builders = new StringBuilder?[SectionCount];
        foreach (Token token in Parse(raw ?? string.Empty))
        {
            if (token.Kind is TokenKind.Text or TokenKind.Field)
            {
                (builders[token.Section] ??= new StringBuilder()).Append(token.Kind == TokenKind.Field ? " " : token.Plain);
            }
        }

        var texts = new string[SectionCount];
        for (int section = 0; section < SectionCount; section++)
        {
            texts[section] = builders[section]?.ToString() ?? string.Empty;
        }

        return texts;
    }

    /// <summary>
    /// Applies the edits of the sections and returns the new stored string. The codes stay where they are; a replacement goes
    /// into the first piece of text that the edited range touches and the later pieces are cut (see <see cref="TextEdits.ApplyToRuns"/>).
    /// A string without edits comes back unchanged.
    /// </summary>
    /// <param name="raw">The stored string, with its codes.</param>
    /// <param name="editsBySection">For each section, the edits in text order with offsets over <see cref="GetSectionTexts"/>, or null.</param>
    public static string ApplyEdits(string raw, ResolvedEdit[]?[] editsBySection)
    {
        ArgumentNullException.ThrowIfNull(raw);
        ArgumentNullException.ThrowIfNull(editsBySection);

        List<Token> tokens = Parse(raw);
        var replaced = new string?[tokens.Count];
        bool changed = false;
        for (int section = 0; section < SectionCount && section < editsBySection.Length; section++)
        {
            ResolvedEdit[]? edits = editsBySection[section];
            if (edits is not { Length: > 0 })
            {
                continue;
            }

            var indexes = new List<int>();
            var runs = new List<string>();
            for (int i = 0; i < tokens.Count; i++)
            {
                Token token = tokens[i];
                if (token.Section == section && token.Kind is TokenKind.Text or TokenKind.Field)
                {
                    indexes.Add(i);
                    runs.Add(token.Kind == TokenKind.Field ? " " : token.Plain);
                }
            }

            string[] updated = TextEdits.ApplyToRuns(runs, edits);
            for (int k = 0; k < updated.Length; k++)
            {
                // The result for a field is dropped: the code itself is always kept.
                if (tokens[indexes[k]].Kind == TokenKind.Text && !string.Equals(updated[k], runs[k], StringComparison.Ordinal))
                {
                    replaced[indexes[k]] = updated[k];
                    changed = true;
                }
            }
        }

        if (!changed)
        {
            return raw;
        }

        var builder = new StringBuilder(raw.Length);
        for (int i = 0; i < tokens.Count; i++)
        {
            if (replaced[i] is not { } text)
            {
                builder.Append(tokens[i].Raw);
                continue;
            }

            // A digit right after a size code would be read as part of the size.
            if (i > 0 && tokens[i - 1].Kind == TokenKind.Size && text.Length > 0 && char.IsAsciiDigit(text[0]))
            {
                builder.Append(' ');
            }

            builder.Append(text.Replace("&", "&&", StringComparison.Ordinal));
        }

        return builder.ToString();
    }

    private static List<Token> Parse(string raw)
    {
        var tokens = new List<Token>();
        var rawText = new StringBuilder();
        var plainText = new StringBuilder();
        int section = CenterSection;
        int position = 0;
        while (position < raw.Length)
        {
            char current = raw[position];
            if (current != '&')
            {
                rawText.Append(current);
                plainText.Append(current);
                position++;
                continue;
            }

            if (position + 1 < raw.Length && raw[position + 1] == '&')
            {
                rawText.Append("&&");
                plainText.Append('&');
                position += 2;
                continue;
            }

            int length = MatchCode(raw, position);
            if (length == 0)
            {
                // An unknown code or a lone ampersand at the end is plain text, so the string always round-trips.
                rawText.Append('&');
                plainText.Append('&');
                position++;
                continue;
            }

            if (rawText.Length > 0)
            {
                tokens.Add(new Token(TokenKind.Text, rawText.ToString(), plainText.ToString(), section));
                rawText.Clear();
                plainText.Clear();
            }

            char letter = raw[position + 1];
            int newSection = SectionCodes.IndexOf(letter, StringComparison.Ordinal);
            if (newSection >= 0)
            {
                section = newSection;
            }

            TokenKind kind = FieldCodes.Contains(letter, StringComparison.Ordinal)
                ? TokenKind.Field
                : char.IsAsciiDigit(letter) ? TokenKind.Size : TokenKind.Code;
            tokens.Add(new Token(kind, raw.Substring(position, length), string.Empty, section));
            position += length;
        }

        if (rawText.Length > 0)
        {
            tokens.Add(new Token(TokenKind.Text, rawText.ToString(), plainText.ToString(), section));
        }

        return tokens;
    }

    // The length of the code that starts at the ampersand at 'start', or 0 when it is not a code.
    private static int MatchCode(string raw, int start)
    {
        if (start + 1 >= raw.Length)
        {
            return 0;
        }

        char letter = raw[start + 1];
        if (SectionCodes.Contains(letter, StringComparison.Ordinal)
            || FormatCodes.Contains(letter, StringComparison.Ordinal)
            || FieldCodes.Contains(letter, StringComparison.Ordinal))
        {
            return 2;
        }

        if (letter == '"')
        {
            int close = raw.IndexOf('"', start + 2);
            return close < 0 ? 0 : close - start + 1;
        }

        if (letter == 'K')
        {
            return IsColour(raw, start + 2) ? 2 + ColourLength : 0;
        }

        if (char.IsAsciiDigit(letter))
        {
            int digits = 1;
            while (digits < MaxSizeDigits && start + 1 + digits < raw.Length && char.IsAsciiDigit(raw[start + 1 + digits]))
            {
                digits++;
            }

            return 1 + digits;
        }

        return 0;
    }

    // Six hex digits (RRGGBB), or the theme form: two digits, a sign and three digits (for example 01+000, 04-025).
    private static bool IsColour(string raw, int start)
    {
        if (start + ColourLength > raw.Length)
        {
            return false;
        }

        ReadOnlySpan<char> value = raw.AsSpan(start, ColourLength);
        bool rgb = true;
        foreach (char c in value)
        {
            rgb &= char.IsAsciiHexDigit(c);
        }

        return rgb
            || (char.IsAsciiDigit(value[0]) && char.IsAsciiDigit(value[1]) && value[2] is '+' or '-'
                && char.IsAsciiDigit(value[3]) && char.IsAsciiDigit(value[4]) && char.IsAsciiDigit(value[5]));
    }
}
