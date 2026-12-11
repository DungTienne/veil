using Veil.Core.Model;

namespace Veil.Core.Redaction;

/// <summary>Replaces the value with its label, such as <c>[SĐT]</c>.</summary>
/// <param name="label">The label from the rule, or null to use the default label of the kind.</param>
internal sealed class LabelStrategy(string? label) : IRedactionStrategy
{
    /// <inheritdoc />
    public RedactionMethod Method => RedactionMethod.Label;

    /// <inheritdoc />
    public string Replace(Finding finding, PseudonymMap pseudonyms)
    {
        ArgumentNullException.ThrowIfNull(finding);
        return string.Concat("[", DefaultLabels.Resolve(label, finding.Kind), "]");
    }
}
