using Veil.Core.Model;

namespace Veil.App.ViewModels;

/// <summary>A chip showing how many values of one kind were replaced, for example "2 SĐT".</summary>
/// <param name="Kind">Kind of data the chip counts.</param>
/// <param name="Text">The localized chip text, count included.</param>
public sealed record KindChip(FindingKind Kind, string Text)
{
    /// <summary>Gets a value indicating whether the chip counts phone numbers.</summary>
    public bool IsPhone => Kind == FindingKind.Phone;

    /// <summary>Gets a value indicating whether the chip counts email addresses.</summary>
    public bool IsEmail => Kind == FindingKind.Email;

    /// <summary>Gets a value indicating whether the chip counts identity numbers (citizen or legacy).</summary>
    public bool IsId => Kind is FindingKind.CitizenId or FindingKind.LegacyId;

    /// <summary>Gets a value indicating whether the chip counts the values of a custom rule.</summary>
    public bool IsCustom => Kind == FindingKind.Custom;

    /// <summary>Gets the icon name; the view resolves the <c>Icon.&lt;name&gt;.regular</c> resource.</summary>
    public string IconName => Kind switch
    {
        FindingKind.Phone => "phone",
        FindingKind.Email => "mail",
        FindingKind.CitizenId or FindingKind.LegacyId => "contact_card",
        _ => "tag",
    };
}
