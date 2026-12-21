namespace Veil.Core.Model;

/// <summary>A piece of document text handed to detectors.</summary>
/// <param name="Location">Where the text was read from.</param>
/// <param name="Text">The text to scan.</param>
/// <param name="Context">
/// Nearby text for keyword-aware detectors (for example a column header or the preceding paragraph), or null.
/// </param>
/// <param name="Row">
/// For a cell or formula literal below the header row of a spreadsheet: the value cells of the same row that sit
/// under a column header (formula cells are not included), or null. All segments of one row share the same list.
/// </param>
public sealed record TextSegment(Location Location, string Text, string? Context = null, IReadOnlyList<RowCell>? Row = null)
{
    /// <summary>
    /// For a spreadsheet cell whose value is a number or a date: how the cell stored it (the raw value of the file), so a
    /// finding that covers the whole cell can remember it for a later restore (plan 24). Null for every other segment.
    /// </summary>
    public OriginalCell? Cell { get; init; }

    /// <summary>Two segments are equal when all their members are equal; the rows are compared cell by cell.</summary>
    /// <param name="other">The segment to compare with.</param>
    public bool Equals(TextSegment? other) =>
        other is not null
        && EqualityComparer<Location>.Default.Equals(Location, other.Location)
        && string.Equals(Text, other.Text, StringComparison.Ordinal)
        && string.Equals(Context, other.Context, StringComparison.Ordinal)
        && EqualityComparer<OriginalCell>.Default.Equals(Cell, other.Cell)
        && (ReferenceEquals(Row, other.Row) || (Row is not null && other.Row is not null && Row.SequenceEqual(other.Row)));

    /// <inheritdoc />
    public override int GetHashCode() => HashCode.Combine(Location, Text, Context, Row?.Count);
}
