namespace Veil.Core.Model;

/// <summary>Rule that treats the text following a label (for example "Họ tên:") as sensitive.</summary>
/// <param name="Id">Stable identifier of the rule.</param>
/// <param name="Name">Display name of the rule.</param>
/// <param name="Enabled">Whether the rule takes part in scanning.</param>
/// <param name="Redaction">How matched values are replaced.</param>
/// <param name="Labels">The labels that introduce a sensitive value.</param>
/// <param name="End">Where the value after a label ends.</param>
/// <param name="WordCount">Number of words in the value when <paramref name="End"/> is <see cref="LabelValueEnd.WordCount"/>.</param>
public sealed record LabelRule(
    string Id,
    string Name,
    bool Enabled,
    RedactionOptions Redaction,
    IReadOnlyList<string> Labels,
    LabelValueEnd End,
    int WordCount = 3) : Rule(Id, Name, Enabled, Redaction);
