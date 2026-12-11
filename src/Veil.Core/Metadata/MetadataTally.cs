namespace Veil.Core.Metadata;

/// <summary>Collects the counts of one cleaning run.</summary>
internal sealed class MetadataTally
{
    private readonly int[] _counts = new int[Enum.GetValues<MetadataCategory>().Length];

    /// <summary>Adds to the count of a group.</summary>
    /// <param name="category">The group.</param>
    /// <param name="count">How many items were removed.</param>
    public void Add(MetadataCategory category, int count = 1) => _counts[(int)category] += count;

    /// <summary>Builds the report.</summary>
    public MetadataReport ToReport() =>
        new(Enum.GetValues<MetadataCategory>().ToDictionary(category => category, category => _counts[(int)category]));
}
