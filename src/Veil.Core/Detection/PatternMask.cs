using System.Text;
using System.Text.RegularExpressions;

namespace Veil.Core.Detection;

/// <summary>Converts a simple pattern mask such as <c>KH-####</c> to a regular expression.</summary>
internal static class PatternMask
{
    // Same boundary class as keywords: letters, digits and loose diacritics.
    private const string WordChar = @"[\p{L}\p{N}\p{M}]";

    /// <summary>
    /// <c>#</c> is one digit, <c>A</c> one letter (any script, so Vietnamese accents count), <c>*</c> one letter or digit,
    /// whitespace is any run of whitespace, every other character is a literal. Compare with <see cref="RegexOptions.IgnoreCase"/>.
    /// A mask only matches a whole word: an edge that is a symbol, letter or digit must not touch another letter or digit.
    /// </summary>
    /// <param name="mask">The mask as entered.</param>
    /// <returns>The regular expression text; empty when the mask is blank.</returns>
    public static string ToRegex(string mask)
    {
        ArgumentNullException.ThrowIfNull(mask);
        string trimmed = ComposedText.ComposeLiteral(mask).Trim();
        if (trimmed.Length == 0)
        {
            return string.Empty;
        }

        var builder = new StringBuilder(trimmed.Length * 8);
        if (IsWordEdge(trimmed[0]))
        {
            builder.Append($"(?<!{WordChar})");
        }

        for (int i = 0; i < trimmed.Length; i++)
        {
            char ch = trimmed[i];
            switch (ch)
            {
                case '#':
                    builder.Append("[0-9]");
                    break;
                case 'A':
                    builder.Append(@"\p{L}");
                    break;
                case '*':
                    builder.Append(@"[\p{L}\p{N}]");
                    break;
                case var space when char.IsWhiteSpace(space):
                    while (i + 1 < trimmed.Length && char.IsWhiteSpace(trimmed[i + 1]))
                    {
                        i++;
                    }

                    builder.Append(@"\s+");
                    break;
                default:
                    builder.Append(Regex.Escape(ch.ToString()));
                    break;
            }
        }

        if (IsWordEdge(trimmed[^1]))
        {
            builder.Append($"(?!{WordChar})");
        }

        return builder.ToString();
    }

    private static bool IsWordEdge(char ch) => ch is '#' or '*' || char.IsLetterOrDigit(ch);
}
