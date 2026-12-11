using System.Text;

namespace Veil.Core.Documents.Xlsx;

/// <summary>
/// Rewrites the column names inside the structured references of a formula (<c>Table1[Col]</c>,
/// <c>Table1[[#This Row],[Col]]</c>, <c>[@Col]</c>, <c>Table1[[Col1]:[Col2]]</c>) when a table column is renamed.
/// String literals and quoted sheet names are skipped.
/// </summary>
internal static class StructuredReferences
{
    /// <summary>Rewrites a formula.</summary>
    /// <param name="formula">The formula text as stored in the file.</param>
    /// <param name="defaultTable">Name of the table that holds the formula (for references without a table name), or null.</param>
    /// <param name="getRenames">Gives the renamed columns (old name to new name, case-insensitive) of a table, or null when it has none.</param>
    /// <returns>The formula with the new names; the same instance when nothing changed.</returns>
    public static string Rewrite(string formula, string? defaultTable, Func<string, IReadOnlyDictionary<string, string>?> getRenames)
    {
        ArgumentNullException.ThrowIfNull(formula);
        ArgumentNullException.ThrowIfNull(getRenames);

        if (formula.IndexOf('[', StringComparison.Ordinal) < 0)
        {
            return formula;
        }

        StringBuilder? builder = null;
        int copied = 0;
        int i = 0;
        while (i < formula.Length)
        {
            char current = formula[i];
            if (current == '"')
            {
                i = SkipQuoted(formula, i, '"');
            }
            else if (current == '\'')
            {
                i = SkipQuoted(formula, i, '\'');
            }
            else if (current == '[')
            {
                int end = FindGroupEnd(formula, i);
                if (end < 0)
                {
                    break;
                }

                int nameStart = i;
                while (nameStart > 0 && IsIdentifierChar(formula[nameStart - 1]))
                {
                    nameStart--;
                }

                string? table = nameStart < i ? formula[nameStart..i] : defaultTable;
                IReadOnlyDictionary<string, string>? renames = table is null ? null : getRenames(table);
                if (renames is not null)
                {
                    string group = formula[i..end];
                    string rewritten = RewriteGroup(group, renames);
                    if (!string.Equals(group, rewritten, StringComparison.Ordinal))
                    {
                        builder ??= new StringBuilder(formula.Length + 16);
                        builder.Append(formula, copied, i - copied).Append(rewritten);
                        copied = end;
                    }
                }

                i = end;
            }
            else
            {
                i++;
            }
        }

        if (builder is null)
        {
            return formula;
        }

        return builder.Append(formula, copied, formula.Length - copied).ToString();
    }

    /// <summary>Escapes a column name for use between brackets: <c>[</c>, <c>]</c>, <c>#</c> and <c>'</c> get a leading <c>'</c>.</summary>
    /// <param name="name">The column name.</param>
    public static string Escape(string name)
    {
        ArgumentNullException.ThrowIfNull(name);

        StringBuilder? builder = null;
        for (int i = 0; i < name.Length; i++)
        {
            if (name[i] is '[' or ']' or '#' or '\'')
            {
                builder ??= new StringBuilder(name, 0, i, name.Length + 4);
                builder.Append('\'');
            }

            builder?.Append(name[i]);
        }

        return builder?.ToString() ?? name;
    }

    private static string RewriteGroup(string group, IReadOnlyDictionary<string, string> renames)
    {
        string inner = group[1..^1];
        if (inner.StartsWith('[') || inner.StartsWith("@[", StringComparison.Ordinal))
        {
            return RewriteNestedGroup(inner, renames);
        }

        bool hasAt = inner.StartsWith('@');
        string body = hasAt ? inner[1..] : inner;
        if (body.Length == 0 || body[0] == '#')
        {
            return group;
        }

        if (!renames.TryGetValue(Unescape(body), out string? newName))
        {
            return group;
        }

        string escaped = Escape(newName);
        bool needsInnerBrackets = NeedsInnerBrackets(newName);
        string column = needsInnerBrackets ? "[" + escaped + "]" : escaped;
        return "[" + (hasAt ? "@" : string.Empty) + column + "]";
    }

    // Forms such as [[#This Row],[Col]], [@[Col name]] and [[Col1]:[Col2]]: only the column items change.
    private static string RewriteNestedGroup(string inner, IReadOnlyDictionary<string, string> renames)
    {
        var builder = new StringBuilder(inner.Length + 8);
        int i = 0;
        bool changed = false;
        while (i < inner.Length)
        {
            if (inner[i] != '[')
            {
                builder.Append(inner[i++]);
                continue;
            }

            int end = FindGroupEnd(inner, i);
            if (end < 0)
            {
                builder.Append(inner, i, inner.Length - i);
                break;
            }

            string item = inner[(i + 1)..(end - 1)];
            if (item.Length > 0 && item[0] != '#' && renames.TryGetValue(Unescape(item), out string? newName))
            {
                builder.Append('[').Append(Escape(newName)).Append(']');
                changed = true;
            }
            else
            {
                builder.Append(inner, i, end - i);
            }

            i = end;
        }

        return changed ? "[" + builder + "]" : "[" + inner + "]";
    }

    private static string Unescape(string text)
    {
        if (!text.Contains('\'', StringComparison.Ordinal))
        {
            return text;
        }

        var builder = new StringBuilder(text.Length);
        for (int i = 0; i < text.Length; i++)
        {
            if (text[i] == '\'' && i + 1 < text.Length)
            {
                i++;
            }

            builder.Append(text[i]);
        }

        return builder.ToString();
    }

    // A name with anything but letters, digits and underscores needs the extra pair of brackets ([[Total $]]).
    private static bool NeedsInnerBrackets(string name)
    {
        foreach (char ch in name)
        {
            if (!char.IsLetterOrDigit(ch) && ch != '_')
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsIdentifierChar(char ch) => char.IsLetterOrDigit(ch) || ch is '_' or '.' or '\\';

    // The index after the bracket that closes the one at openIndex; a quote escapes the next character.
    private static int FindGroupEnd(string text, int openIndex)
    {
        int depth = 0;
        for (int i = openIndex; i < text.Length; i++)
        {
            char current = text[i];
            if (current == '\'' && i + 1 < text.Length)
            {
                i++;
            }
            else if (current == '[')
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
        }

        return -1;
    }

    // Skips a "string literal" or a 'sheet name' (a doubled quote stands for one quote inside).
    private static int SkipQuoted(string text, int quoteIndex, char quote)
    {
        int i = quoteIndex + 1;
        while (i < text.Length)
        {
            if (text[i] == quote)
            {
                if (i + 1 < text.Length && text[i + 1] == quote)
                {
                    i += 2;
                    continue;
                }

                return i + 1;
            }

            i++;
        }

        return text.Length;
    }
}
