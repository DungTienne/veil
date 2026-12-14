using Veil.Core.Detection;
using Veil.Core.Model;

namespace Veil.Core.Pipeline;

/// <summary>
/// The key the review screen groups findings by: the same value of the same kind found by the same rule. The key of the
/// value is normalized exactly like the pseudonym map and the allowlist do it (<c>0912 345 678</c> and <c>+84912345678</c>
/// are one value, an email is compared without regard to case), so a group is also the unit of one pseudonym.
/// </summary>
/// <param name="Kind">Category of the value.</param>
/// <param name="RuleId">Id of the rule that found the value, or null for a finding without a rule.</param>
/// <param name="Key">The normalized value. It is derived from sensitive data and is never printed by <see cref="ToString"/>.</param>
public readonly record struct ValueGroupKey(FindingKind Kind, string? RuleId, string Key)
{
    /// <summary>Gets the group of a finding.</summary>
    /// <param name="finding">The finding.</param>
    /// <returns>The key of the group the finding belongs to.</returns>
    public static ValueGroupKey For(Finding finding)
    {
        ArgumentNullException.ThrowIfNull(finding);
        return new ValueGroupKey(finding.Kind, finding.RuleId, ValueKey.For(finding.Kind, finding.Value));
    }

    /// <summary>Prints the kind and the rule only, because <see cref="Key"/> is derived from the value.</summary>
    /// <returns>A text such as <c>ValueGroupKey { Kind = Phone, RuleId = builtin.phone }</c>.</returns>
    public override string ToString() => $"ValueGroupKey {{ Kind = {Kind}, RuleId = {RuleId} }}";
}
