namespace Veil.Core.Model;

/// <summary>Rule that matches a list of keywords. Vietnamese diacritics are always significant.</summary>
/// <param name="Id">Stable identifier of the rule.</param>
/// <param name="Name">Display name of the rule.</param>
/// <param name="Enabled">Whether the rule takes part in scanning.</param>
/// <param name="Redaction">How matched values are replaced.</param>
/// <param name="Values">The keywords to look for.</param>
/// <param name="CaseSensitive">Whether letter case must match. Default is false.</param>
/// <param name="WholeWord">Whether only whole words match. Default is true.</param>
public sealed record KeywordRule(
    string Id,
    string Name,
    bool Enabled,
    RedactionOptions Redaction,
    IReadOnlyList<string> Values,
    bool CaseSensitive = false,
    bool WholeWord = true) : Rule(Id, Name, Enabled, Redaction);
