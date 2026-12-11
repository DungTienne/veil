using Veil.Core.Model;

namespace Veil.Core.Redaction;

/// <summary>Replaces the value with realistic fake data of the same layout, the same for the same value.</summary>
internal sealed class FakeStrategy : IRedactionStrategy
{
    /// <inheritdoc />
    public RedactionMethod Method => RedactionMethod.Fake;

    /// <inheritdoc />
    public string Replace(Finding finding, PseudonymMap pseudonyms)
    {
        ArgumentNullException.ThrowIfNull(finding);
        ArgumentNullException.ThrowIfNull(pseudonyms);
        return pseudonyms.GetFake(finding);
    }
}
