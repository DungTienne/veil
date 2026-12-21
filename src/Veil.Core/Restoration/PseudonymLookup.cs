using System.Diagnostics.CodeAnalysis;
using Veil.Core.Redaction;

namespace Veil.Core.Restoration;

/// <summary>
/// What a restore knows about the pseudonyms of one export or one paste-text session: each pseudonym (<c>[SĐT_001]</c>) and the
/// original it replaced. It is read-only and holds original values, so it is never printed and never written to disk
/// (a <see cref="RecoveryKey"/> is the form that is saved).
/// </summary>
public sealed class PseudonymLookup
{
    private readonly IReadOnlyDictionary<string, RecoveryEntry> _entries;

    private PseudonymLookup(IReadOnlyDictionary<string, RecoveryEntry> entries)
    {
        _entries = entries;
    }

    /// <summary>Gets how many pseudonyms the lookup holds.</summary>
    public int Count => _entries.Count;

    /// <summary>Gets every pseudonym of the lookup, with brackets.</summary>
    public IEnumerable<string> Pseudonyms => _entries.Keys;

    /// <summary>Creates a lookup over the entries of a saved recovery key.</summary>
    /// <param name="key">The unlocked key.</param>
    /// <returns>A lookup that shares the (immutable) entries of the key.</returns>
    public static PseudonymLookup From(RecoveryKey key)
    {
        ArgumentNullException.ThrowIfNull(key);
        return new PseudonymLookup(key.Entries);
    }

    /// <summary>Creates a lookup over a copy of the pseudonyms a live map has made so far (F19).</summary>
    /// <param name="map">The map of a paste-text session.</param>
    /// <returns>A lookup that is not updated by later calls to the map.</returns>
    public static PseudonymLookup From(PseudonymMap map)
    {
        ArgumentNullException.ThrowIfNull(map);
        return new PseudonymLookup(map.SnapshotRecoveryEntries());
    }

    /// <summary>Gets what a pseudonym replaced.</summary>
    /// <param name="pseudonym">The pseudonym as written in the clean files, with brackets and the zero padding.</param>
    /// <param name="entry">The entry of the pseudonym.</param>
    /// <returns><see langword="true"/> when the lookup holds the pseudonym.</returns>
    public bool TryGetEntry(string pseudonym, [NotNullWhen(true)] out RecoveryEntry? entry)
    {
        ArgumentNullException.ThrowIfNull(pseudonym);
        return _entries.TryGetValue(pseudonym, out entry);
    }

    // The entries as they are; used by the matcher to index the labels.
    internal IReadOnlyDictionary<string, RecoveryEntry> Entries => _entries;

    /// <inheritdoc />
    public override string ToString() => $"PseudonymLookup {{ Codes = {_entries.Count} }}";
}
