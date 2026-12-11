using Veil.Core.Model;

namespace Veil.Core.Redaction;

/// <summary>Replaces the value with a numbered pseudonym such as <c>[SĐT_001]</c>, the same for the same value.</summary>
/// <param name="label">The label from the rule, or null to use the default label of the kind.</param>
internal sealed class PseudonymStrategy(string? label) : IRedactionStrategy
{
    /// <inheritdoc />
    public RedactionMethod Method => RedactionMethod.Pseudonym;

    /// <inheritdoc />
    public string Replace(Finding finding, PseudonymMap pseudonyms)
    {
        ArgumentNullException.ThrowIfNull(finding);
        ArgumentNullException.ThrowIfNull(pseudonyms);
        return pseudonyms.GetPseudonym(DefaultLabels.Resolve(label, finding.Kind), finding);
    }
}
