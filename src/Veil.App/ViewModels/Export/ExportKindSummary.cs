namespace Veil.App.ViewModels.Export;

/// <summary>One line of the summary beside the options: how many values of a kind will be replaced, and in how many places.</summary>
/// <param name="Chip">The chip of the kind (icon and name).</param>
/// <param name="ValueCount">The number of different values of the kind that will be replaced.</param>
/// <param name="OccurrenceCount">The number of places of the kind that will be replaced.</param>
public sealed record ExportKindSummary(KindChip Chip, int ValueCount, int OccurrenceCount)
{
    /// <summary>Gets <see cref="ValueCount"/> with the thousands separator.</summary>
    public string ValueCountText => FileSizeFormatter.FormatCount(ValueCount);

    /// <summary>Gets <see cref="OccurrenceCount"/> with the thousands separator.</summary>
    public string OccurrenceCountText => FileSizeFormatter.FormatCount(OccurrenceCount);
}
