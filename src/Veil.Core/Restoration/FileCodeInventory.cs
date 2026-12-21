using Veil.Core.Documents;

namespace Veil.Core.Restoration;

/// <summary>The codes of the exact shape <c>[LABEL_n]</c> that one file has, whatever key they belong to.</summary>
/// <param name="Path">Full path of the file.</param>
/// <param name="Error">Why the file could not be read; null when it was read.</param>
/// <param name="Codes">The different codes, with brackets.</param>
public sealed record FileCodeInventory(string Path, FileErrorCode? Error, IReadOnlySet<string> Codes);
