using Veil.App.Resources;
using Veil.Core.Model;

namespace Veil.App.ViewModels.Review;

/// <summary>One choice of the "how to handle this value" list: a redaction method, or the method of the rule.</summary>
/// <param name="Method">The method chosen for the value; null means the rule of the value decides.</param>
/// <param name="Text">The localized name of the choice.</param>
public sealed record OverrideChoice(RedactionMethod? Method, string Text)
{
    /// <inheritdoc />
    public override string ToString() => Text; // The text a screen reader reads for the selected item.

    /// <summary>Gets every choice in the order of the list: the rule first, then the six methods.</summary>
    public static IReadOnlyList<OverrideChoice> All { get; } =
    [
        new(null, Strings.Review_Method_Default_Text),
        new(RedactionMethod.Remove, Strings.Review_Method_Remove_Text),
        new(RedactionMethod.MaskAll, Strings.Review_Method_MaskAll_Text),
        new(RedactionMethod.MaskPartial, Strings.Review_Method_MaskPartial_Text),
        new(RedactionMethod.Label, Strings.Review_Method_Label_Text),
        new(RedactionMethod.Pseudonym, Strings.Review_Method_Pseudonym_Text),
        new(RedactionMethod.Fake, Strings.Review_Method_Fake_Text),
    ];

    /// <summary>Gets the choice of a method.</summary>
    /// <param name="method">The method, or null for the choice "by the rule".</param>
    public static OverrideChoice For(RedactionMethod? method) => All.First(choice => choice.Method == method);
}
