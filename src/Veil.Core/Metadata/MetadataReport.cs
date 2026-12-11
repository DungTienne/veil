namespace Veil.Core.Metadata;

/// <summary>
/// What the cleaner removed from one file, counted per group. It never holds a value (an author, a path, a comment text),
/// so it is safe to log and to show.
/// </summary>
/// <remarks>
/// Counting rule: each property, comment, part, document variable or hidden item that was removed counts 1. The revision
/// ids (rsid) of one part count 1 together, however many attributes the part had.
/// </remarks>
/// <param name="Removed">The count of every group; a group that had nothing to remove is 0.</param>
public sealed record MetadataReport(IReadOnlyDictionary<MetadataCategory, int> Removed)
{
    /// <summary>A report of a file that had nothing to remove.</summary>
    public static MetadataReport Empty { get; } = new(
        Enum.GetValues<MetadataCategory>().ToDictionary(category => category, _ => 0));

    /// <summary>The number of items removed over all groups.</summary>
    public int Total => Removed.Values.Sum();

    /// <summary>The number of items removed in a group.</summary>
    /// <param name="category">The group.</param>
    public int Count(MetadataCategory category) => Removed.GetValueOrDefault(category);
}
