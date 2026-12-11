using Veil.Core.Model;

namespace Veil.Core.Detection;

/// <summary>
/// Finds every value under the columns that a <see cref="ColumnRule"/> selects: the whole content of each cell (of a Word table, each paragraph of a cell) and of
/// each string literal of a formula below the header row. A header is selected when it contains the rule text as whole
/// words (case-insensitive, diacritics significant); all selected columns apply.
/// </summary>
public sealed class ColumnDetector : IDetector
{
    private readonly string _ruleId;
    private readonly HeaderMatcher _header;

    /// <summary>Creates the detector.</summary>
    /// <param name="rule">The column rule. A rule without header text yields a detector that finds nothing.</param>
    public ColumnDetector(ColumnRule rule)
    {
        ArgumentNullException.ThrowIfNull(rule);
        _ruleId = rule.Id;
        _header = new HeaderMatcher(rule.HeaderContains);
    }

    /// <inheritdoc />
    public IEnumerable<Finding> Detect(TextSegment segment)
    {
        ArgumentNullException.ThrowIfNull(segment);
        if (!CustomFinding.IsTableValue(segment) || segment.Context is not { } header || !_header.IsMatch(header))
        {
            return [];
        }

        return CustomFinding.CreateWholeText(segment, _ruleId) is { } finding ? [finding] : [];
    }
}
