using Veil.Core.Model;

namespace Veil.Core.Redaction;

/// <summary>Masks part of the value; what stays visible depends on the kind of data (see <see cref="Masking"/>).</summary>
internal sealed class MaskPartialStrategy : IRedactionStrategy
{
    /// <inheritdoc />
    public RedactionMethod Method => RedactionMethod.MaskPartial;

    /// <inheritdoc />
    public string Replace(Finding finding, PseudonymMap pseudonyms)
    {
        ArgumentNullException.ThrowIfNull(finding);
        return Masking.MaskPartial(finding.Kind, finding.Value);
    }
}
