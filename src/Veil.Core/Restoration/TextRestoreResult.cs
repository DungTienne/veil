using System.Text;

namespace Veil.Core.Restoration;

/// <summary>The outcome of restoring the codes of a text.</summary>
/// <param name="Text">The text with the restored values in place of the codes. It holds original values.</param>
/// <param name="Restored">Where each restored value stands in <paramref name="Text"/>, in order.</param>
/// <param name="Pending">Fuzzy matches the user has not accepted, in text order; <see cref="TextRestorer.Restore"/> again with some of them accepted.</param>
/// <param name="Unknown">Codes of the right shape that the lookup does not have, in text order; they are left as written.</param>
/// <param name="FoundPseudonyms">Every pseudonym of the lookup that has a code in the text, exact or fuzzy, accepted or not.</param>
/// <param name="ExactCount">How many exact codes were restored.</param>
/// <param name="AcceptedFuzzyCount">How many fuzzy codes were restored because they were accepted.</param>
public sealed record TextRestoreResult(
    string Text,
    IReadOnlyList<RestoredSpan> Restored,
    IReadOnlyList<PendingFuzzyMatch> Pending,
    IReadOnlyList<UnknownCode> Unknown,
    IReadOnlySet<string> FoundPseudonyms,
    int ExactCount,
    int AcceptedFuzzyCount)
{
    // Overrides the synthesized printing: the text holds the restored original values.
    private bool PrintMembers(StringBuilder builder)
    {
        builder.Append("Text = ***(").Append(Text?.Length ?? 0).Append(')')
            .Append(", Restored = ").Append(Restored?.Count ?? 0)
            .Append(", Pending = ").Append(Pending?.Count ?? 0)
            .Append(", Unknown = ").Append(Unknown?.Count ?? 0)
            .Append(", Found = ").Append(FoundPseudonyms?.Count ?? 0);
        return true;
    }
}
