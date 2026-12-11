using Veil.Core.Model;

namespace Veil.Core.Redaction;

/// <summary>Deletes the value.</summary>
internal sealed class RemoveStrategy : IRedactionStrategy
{
    /// <inheritdoc />
    public RedactionMethod Method => RedactionMethod.Remove;

    /// <inheritdoc />
    public string Replace(Finding finding, PseudonymMap pseudonyms)
    {
        ArgumentNullException.ThrowIfNull(finding);
        return string.Empty;
    }
}
