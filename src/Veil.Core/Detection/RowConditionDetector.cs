using Veil.Core.Model;

namespace Veil.Core.Detection;

/// <summary>
/// Finds every value of the rows that a <see cref="RowConditionRule"/> selects. A row is selected when one of its
/// value cells sits under a header that contains the rule header text (whole words, case-insensitive, diacritics
/// significant) and holds the rule value (equal after trimming and collapsing whitespace, ignoring letter case,
/// diacritics significant). Every value cell (of a Word table, every paragraph of a cell) and formula string literal of a selected row is a finding; the row is
/// kept. Formula cells are never tested against the value.
/// </summary>
public sealed class RowConditionDetector : IDetector
{
    private readonly string _ruleId;
    private readonly HeaderMatcher _header;
    private readonly string _value;

    // The segments of a row share one Row list, so the verdict of the last row seen answers its other segments.
    // A race only repeats the computation; the holder is immutable.
    private RowVerdict? _lastVerdict;

    /// <summary>Creates the detector.</summary>
    /// <param name="rule">The row condition rule. A rule without header text or value yields a detector that finds nothing.</param>
    public RowConditionDetector(RowConditionRule rule)
    {
        ArgumentNullException.ThrowIfNull(rule);
        _ruleId = rule.Id;
        _header = new HeaderMatcher(rule.ColumnHeader);
        _value = string.IsNullOrWhiteSpace(rule.Value) ? string.Empty : CollapseWhitespace(ComposedText.ComposeLiteral(rule.Value));
    }

    /// <inheritdoc />
    public IEnumerable<Finding> Detect(TextSegment segment)
    {
        ArgumentNullException.ThrowIfNull(segment);
        if (_value.Length == 0 || segment.Row is not { } row || !CustomFinding.IsTableValue(segment) || !RowMatches(row))
        {
            return [];
        }

        return CustomFinding.CreateWholeText(segment, _ruleId) is { } finding ? [finding] : [];
    }

    private bool RowMatches(IReadOnlyList<RowCell> row)
    {
        RowVerdict? last = _lastVerdict;
        if (last is not null && ReferenceEquals(last.Row, row))
        {
            return last.Matches;
        }

        bool matches = false;
        foreach (RowCell cell in row)
        {
            if (_header.IsMatch(cell.Header) && EqualsCondition(cell.Text))
            {
                matches = true;
                break;
            }
        }

        _lastVerdict = new RowVerdict(row, matches);
        return matches;
    }

    private bool EqualsCondition(string text)
    {
        ReadOnlySpan<char> trimmed = ComposedText.From(text).Text.AsSpan().Trim();
        return NeedsCollapsing(trimmed)
            ? string.Equals(CollapseWhitespace(trimmed.ToString()), _value, StringComparison.OrdinalIgnoreCase)
            : MemoryExtensions.Equals(trimmed, _value, StringComparison.OrdinalIgnoreCase);
    }

    // True when the text has a whitespace run other than a single space.
    private static bool NeedsCollapsing(ReadOnlySpan<char> text)
    {
        bool previousWasSpace = false;
        foreach (char ch in text)
        {
            bool isSpace = char.IsWhiteSpace(ch);
            if (isSpace && (ch != ' ' || previousWasSpace))
            {
                return true;
            }

            previousWasSpace = isSpace;
        }

        return false;
    }

    private static string CollapseWhitespace(string text) =>
        string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    private sealed record RowVerdict(IReadOnlyList<RowCell> Row, bool Matches);
}
