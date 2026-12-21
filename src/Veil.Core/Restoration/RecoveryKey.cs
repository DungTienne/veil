using System.Text;

namespace Veil.Core.Restoration;

/// <summary>
/// The table that turns the pseudonyms of one export batch (<c>[SĐT_001]</c>) back into the original values (plan 24, ADR-019).
/// It holds original values, so it is only ever kept on disk encrypted (<see cref="RecoveryKeyCipher"/>).
/// </summary>
/// <param name="Id">Identifies the key; also the name of its file.</param>
/// <param name="CreatedAt">When the export that made the key finished. Kept in UTC.</param>
/// <param name="SourceFileNames">File names (no folders) of the source files whose pseudonyms are in the key.</param>
/// <param name="Entries">Pseudonym (with brackets, as written in the clean files) to what it replaced.</param>
public sealed record RecoveryKey(
    Guid Id,
    DateTimeOffset CreatedAt,
    IReadOnlyList<string> SourceFileNames,
    IReadOnlyDictionary<string, RecoveryEntry> Entries)
{
    // Overrides the synthesized printing: the file names and the entries are the sensitive part of a key.
    private bool PrintMembers(StringBuilder builder)
    {
        builder.Append("Id = ").Append(Id)
            .Append(", CreatedAt = ").Append(CreatedAt)
            .Append(", Codes = ").Append(Entries?.Count ?? 0);
        return true;
    }
}
