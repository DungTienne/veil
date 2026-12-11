using Veil.Core.Model;

namespace Veil.Core.Redaction;

/// <summary>Masks every letter and digit with <c>*</c>, keeping the length and the separators.</summary>
internal sealed class MaskAllStrategy : IRedactionStrategy
{
    /// <inheritdoc />
    public RedactionMethod Method => RedactionMethod.MaskAll;

    /// <inheritdoc />
    public string Replace(Finding finding, PseudonymMap pseudonyms)
    {
        ArgumentNullException.ThrowIfNull(finding);
        return Masking.MaskAll(finding.Value);
    }
}
