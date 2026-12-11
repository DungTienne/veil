using Veil.Core.Model;

namespace Veil.Core.Redaction;

/// <summary>Produces the replacement text for a finding using one <see cref="RedactionMethod"/>.</summary>
public interface IRedactionStrategy
{
    /// <summary>The method this strategy implements.</summary>
    RedactionMethod Method { get; }

    /// <summary>Builds the replacement for a finding.</summary>
    /// <param name="finding">The finding to replace.</param>
    /// <param name="pseudonyms">Shared pseudonym state for the current job.</param>
    string Replace(Finding finding, PseudonymMap pseudonyms);
}
