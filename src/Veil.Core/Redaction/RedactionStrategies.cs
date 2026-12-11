using Veil.Core.Model;

namespace Veil.Core.Redaction;

/// <summary>Creates the strategy that implements a <see cref="RedactionMethod"/>.</summary>
public static class RedactionStrategies
{
    /// <summary>Creates the strategy for the options of a rule.</summary>
    /// <param name="options">The method and optional label chosen for the rule.</param>
    /// <returns>A strategy that is safe to reuse for every finding of the rule.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The method is not a defined <see cref="RedactionMethod"/>.</exception>
    public static IRedactionStrategy Create(RedactionOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        return options.Method switch
        {
            RedactionMethod.Remove => new RemoveStrategy(),
            RedactionMethod.MaskAll => new MaskAllStrategy(),
            RedactionMethod.MaskPartial => new MaskPartialStrategy(),
            RedactionMethod.Label => new LabelStrategy(options.Label),
            RedactionMethod.Pseudonym => new PseudonymStrategy(options.Label),
            RedactionMethod.Fake => new FakeStrategy(),
            _ => throw new ArgumentOutOfRangeException(nameof(options), options.Method, "Unknown redaction method."),
        };
    }
}
