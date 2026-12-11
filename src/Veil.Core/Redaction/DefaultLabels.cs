using Veil.Core.Model;

namespace Veil.Core.Redaction;

/// <summary>Labels used when a rule does not set its own.</summary>
internal static class DefaultLabels
{
    /// <summary>Gets the default label of a kind of data.</summary>
    /// <param name="kind">The kind of data.</param>
    /// <returns>The label without brackets.</returns>
    public static string For(FindingKind kind) => kind switch
    {
        FindingKind.Phone => "SĐT",
        FindingKind.Email => "EMAIL",
        FindingKind.CitizenId => "CCCD",
        FindingKind.LegacyId => "CMND",
        _ => "DỮ_LIỆU",
    };

    /// <summary>Uses the label of the rule when it has one, otherwise the default label of the kind.</summary>
    /// <param name="label">The label from the rule options, may be null or blank.</param>
    /// <param name="kind">The kind of data.</param>
    /// <returns>The label to use.</returns>
    public static string Resolve(string? label, FindingKind kind) =>
        string.IsNullOrWhiteSpace(label) ? For(kind) : label.Trim();
}
