namespace Veil.Core.Documents.Xlsx;

/// <summary>
/// Finds the string literals of a cell formula. Quotes inside a literal are doubled (<c>"say ""hi"""</c>); text inside
/// single-quoted sheet names and bracketed table or workbook references is not a literal.
/// </summary>
internal static class FormulaLiterals
{
    /// <summary>Finds every string literal of the formula, empty ones included, in order.</summary>
    /// <param name="formula">The formula text as stored in the file, without a leading <c>=</c>.</param>
    public static List<FormulaLiteral> Find(string formula)
    {
        ArgumentNullException.ThrowIfNull(formula);

        var literals = new List<FormulaLiteral>();
        FindInto(formula, literals);
        return literals;
    }

    /// <summary>Same as <see cref="Find"/> but appends to a list the caller reuses, to avoid an allocation per formula.</summary>
    /// <param name="formula">The formula text as stored in the file.</param>
    /// <param name="literals">Receives the literals; it is not cleared first.</param>
    public static void FindInto(string formula, List<FormulaLiteral> literals)
    {
        ArgumentNullException.ThrowIfNull(formula);
        ArgumentNullException.ThrowIfNull(literals);

        int i = 0;
        while (i < formula.Length)
        {
            switch (formula[i])
            {
                case '\'':
                    i = SkipSheetName(formula, i);
                    break;
                case '[':
                    i = SkipBrackets(formula, i);
                    break;
                case '"':
                    i = ReadLiteral(formula, i, literals);
                    break;
                default:
                    i++;
                    break;
            }
        }
    }

    /// <summary>Escapes text for use inside a formula literal (each <c>"</c> becomes <c>""</c>).</summary>
    /// <param name="text">The unescaped text.</param>
    public static string Escape(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        return text.Contains('"', StringComparison.Ordinal) ? text.Replace("\"", "\"\"", StringComparison.Ordinal) : text;
    }

    /// <summary>Replaces the text of some literals of a formula; each new text is escaped.</summary>
    /// <param name="formula">The formula the literals were found in.</param>
    /// <param name="changes">The literals to change, in the order they appear in the formula, with their new (unescaped) text.</param>
    public static string Splice(string formula, IReadOnlyList<(FormulaLiteral Literal, string NewText)> changes)
    {
        ArgumentNullException.ThrowIfNull(formula);
        ArgumentNullException.ThrowIfNull(changes);

        var builder = new System.Text.StringBuilder(formula.Length);
        int copied = 0;
        foreach ((FormulaLiteral literal, string newText) in changes)
        {
            builder.Append(formula, copied, literal.Start - copied);
            builder.Append(Escape(newText));
            copied = literal.Start + literal.Length;
        }

        return builder.Append(formula, copied, formula.Length - copied).ToString();
    }

    /// <summary>
    /// Reads a formula that is exactly one string literal, such as the list of a data validation (<c>"a,b,c"</c>).
    /// Surrounding white space is tolerated.
    /// </summary>
    /// <param name="formula">The formula text.</param>
    /// <param name="literal">The literal when the method returns true.</param>
    public static bool TryGetWholeLiteral(string? formula, out FormulaLiteral literal)
    {
        literal = default;
        if (string.IsNullOrWhiteSpace(formula))
        {
            return false;
        }

        ReadOnlySpan<char> trimmed = formula.AsSpan().Trim();
        if (trimmed.Length < 2 || trimmed[0] != '"')
        {
            return false;
        }

        var literals = new List<FormulaLiteral>(1);
        int offset = formula.Length - formula.AsSpan().TrimStart().Length;
        FindInto(formula, literals);
        if (literals.Count != 1)
        {
            return false;
        }

        FormulaLiteral only = literals[0];
        // The literal must start right after the first quote and end at the last one: nothing else in the formula.
        if (only.Start != offset + 1 || only.Start + only.Length != offset + trimmed.Length - 1)
        {
            return false;
        }

        literal = only;
        return true;
    }

    private static int ReadLiteral(string formula, int quoteIndex, List<FormulaLiteral> literals)
    {
        int i = quoteIndex + 1;
        bool hasEscapedQuote = false;
        while (i < formula.Length)
        {
            if (formula[i] != '"')
            {
                i++;
            }
            else if (i + 1 < formula.Length && formula[i + 1] == '"')
            {
                hasEscapedQuote = true;
                i += 2;
            }
            else
            {
                break;
            }
        }

        if (i >= formula.Length)
        {
            // Unterminated literal: malformed formula, nothing reliable to report.
            return formula.Length;
        }

        int start = quoteIndex + 1;
        int length = i - start;
        string raw = formula.Substring(start, length);
        string text = hasEscapedQuote ? raw.Replace("\"\"", "\"", StringComparison.Ordinal) : raw;
        literals.Add(new FormulaLiteral(start, length, text));
        return i + 1;
    }

    private static int SkipSheetName(string formula, int quoteIndex)
    {
        int i = quoteIndex + 1;
        while (i < formula.Length)
        {
            if (formula[i] == '\'')
            {
                if (i + 1 < formula.Length && formula[i + 1] == '\'')
                {
                    i += 2;
                    continue;
                }

                return i + 1;
            }

            i++;
        }

        return formula.Length;
    }

    private static int SkipBrackets(string formula, int openIndex)
    {
        int depth = 0;
        int i = openIndex;
        while (i < formula.Length)
        {
            char current = formula[i];
            if (current == '\'' && i + 1 < formula.Length)
            {
                // In structured references a single quote escapes the next special character.
                i += 2;
                continue;
            }

            if (current == '[')
            {
                depth++;
            }
            else if (current == ']')
            {
                depth--;
                if (depth == 0)
                {
                    return i + 1;
                }
            }

            i++;
        }

        return formula.Length;
    }
}
