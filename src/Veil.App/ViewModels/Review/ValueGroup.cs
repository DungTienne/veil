using Veil.Core.Model;
using Veil.Core.Pipeline;

namespace Veil.App.ViewModels.Review;

/// <summary>
/// All findings of one value across the whole batch (same kind, same rule, same normalized value), as plain data.
/// Built once by <see cref="ReviewSession"/> and never changed; what the user decides lives in <see cref="ValueGroupViewModel"/>.
/// </summary>
internal sealed class ValueGroup
{
    /// <summary>Gets the key of the group.</summary>
    public required ValueGroupKey Key { get; init; }

    /// <summary>Gets the most frequent spelling of the value (the first one seen when several are equally frequent).</summary>
    public required string DisplayValue { get; init; }

    /// <summary>Gets up to three other spellings of the value, most frequent first.</summary>
    public required IReadOnlyList<string> OtherSpellings { get; init; }

    /// <summary>Gets the findings of the group in export order: file order, then the order of the findings of the file.</summary>
    public required OccurrenceRef[] Occurrences { get; init; }

    /// <summary>Gets the highest confidence of the findings.</summary>
    public required Confidence Confidence { get; init; }

    /// <summary>Gets the reasons of all findings, merged.</summary>
    public required FindingEvidence Evidence { get; init; }

    /// <summary>Gets the sheets or parts the value was found in, without repeats, in the order they were first seen.</summary>
    public required IReadOnlyList<string> Places { get; init; }

    /// <summary>Gets the positions of the files that hold the value, ascending.</summary>
    public required int[] FileIndexes { get; init; }

    /// <summary>Gets the distinct pairs of file and place (see <see cref="ReviewSession.FilePlaceKey"/>) the value was found at.</summary>
    public required long[] FilePlaceKeys { get; init; }

    /// <summary>Gets the kind of the value.</summary>
    public FindingKind Kind => Key.Kind;

    /// <summary>Gets the id of the rule that found the value, or null.</summary>
    public string? RuleId => Key.RuleId;

    /// <summary>Gets how many times the value was found.</summary>
    public int Count => Occurrences.Length;
}
