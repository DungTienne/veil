using Veil.Core.Model;

namespace Veil.App.ViewModels.Rules;

/// <summary>One entry of a method drop-down: a redaction method and the text that shows it with an example of its result.</summary>
/// <param name="Method">The redaction method.</param>
/// <param name="Text">The text of the entry, for example "Mã giả nhất quán [SĐT_001]".</param>
public sealed record RedactionMethodOption(RedactionMethod Method, string Text)
{
    /// <summary>Gets the icon name; the view resolves the <c>Icon.&lt;name&gt;.regular</c> resource.</summary>
    public string IconName => Method switch
    {
        RedactionMethod.Remove => "delete",
        RedactionMethod.MaskAll or RedactionMethod.MaskPartial => "eye_off",
        RedactionMethod.Label => "tag",
        RedactionMethod.Pseudonym => "key",
        _ => "sparkle",
    };

    /// <summary>Returns the text, so a screen reader and a drop-down that shows the item as text read the same words.</summary>
    /// <returns>The text of the entry.</returns>
    public override string ToString() => Text;
}
