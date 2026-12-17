using Veil.Core.Model;

namespace Veil.App.ViewModels;

/// <summary>A chip showing how many values of one kind were replaced, for example "2 SĐT".</summary>
/// <param name="Kind">Kind of data the chip counts (for a category chip, a kind of that category that gives it its color).</param>
/// <param name="Text">The localized chip text, count included.</param>
/// <param name="Icon">The icon name of a category chip (a line that stands for several kinds); null takes the icon of <paramref name="Kind"/>.</param>
public sealed record KindChip(FindingKind Kind, string Text, string? Icon = null)
{
    /// <summary>Gets the category of the kind; the chip is colored by it.</summary>
    public FindingCategory Category => FindingKinds.CategoryOf(Kind);

    /// <summary>Gets a value indicating whether the chip counts phone numbers.</summary>
    public bool IsPhone => Kind == FindingKind.Phone;

    /// <summary>Gets a value indicating whether the chip counts email addresses.</summary>
    public bool IsEmail => Kind == FindingKind.Email;

    /// <summary>Gets a value indicating whether the chip counts identity documents (citizen id, passport, tax code and so on).</summary>
    public bool IsId => Category == FindingCategory.Identity;

    /// <summary>Gets a value indicating whether the chip counts bank accounts or payment cards.</summary>
    public bool IsFinance => Category == FindingCategory.Finance;

    /// <summary>Gets a value indicating whether the chip counts the other built-in kinds (birth date, plate, IP, MAC, secret).</summary>
    public bool IsOther => Category == FindingCategory.Other;

    /// <summary>Gets a value indicating whether the chip counts the values of a custom rule.</summary>
    public bool IsCustom => Kind == FindingKind.Custom;

    /// <summary>Gets the icon name; the view resolves the <c>Icon.&lt;name&gt;.regular</c> resource.</summary>
    public string IconName => Icon ?? IconOf(Kind);

    /// <summary>Gets the icon name of a kind.</summary>
    /// <param name="kind">The kind of data.</param>
    public static string IconOf(FindingKind kind) => kind switch
    {
        FindingKind.Phone => "phone",
        FindingKind.Email => "mail",
        FindingKind.CitizenId or FindingKind.LegacyId => "contact_card",
        FindingKind.Passport => "book_globe",
        FindingKind.DriverLicense => "person_board",
        FindingKind.TaxCode => "receipt",
        FindingKind.SocialInsurance => "shield_person",
        FindingKind.HealthInsurance => "heart_pulse",
        FindingKind.BankAccount => "building_bank",
        FindingKind.PaymentCard => "payment",
        FindingKind.DateOfBirth => "calendar",
        FindingKind.LicensePlate => "vehicle_car",
        FindingKind.IpAddress => "globe",
        FindingKind.MacAddress => "router",
        FindingKind.Secret => "key",
        _ => "tag",
    };

    /// <summary>Gets the icon name of a category, for lines and tiles that stand for all its kinds.</summary>
    /// <param name="category">The category.</param>
    public static string IconOf(FindingCategory category) => category switch
    {
        FindingCategory.Contact => "person",
        FindingCategory.Identity => "contact_card",
        FindingCategory.Finance => "building_bank",
        FindingCategory.Other => "more_horizontal",
        _ => "tag",
    };

    /// <summary>Gets the kind that stands for a category when a chip for the whole category is needed (it decides the color).</summary>
    /// <param name="category">The category.</param>
    public static FindingKind RepresentativeOf(FindingCategory category) => category switch
    {
        FindingCategory.Contact => FindingKind.Phone,
        FindingCategory.Identity => FindingKind.CitizenId,
        FindingCategory.Finance => FindingKind.PaymentCard,
        FindingCategory.Other => FindingKind.Secret,
        _ => FindingKind.Custom,
    };

    /// <summary>Creates a chip for a whole category.</summary>
    /// <param name="category">The category.</param>
    /// <param name="text">The chip text.</param>
    public static KindChip ForCategory(FindingCategory category, string text) =>
        new(RepresentativeOf(category), text, IconOf(category));

    /// <summary>
    /// Gets the kind that stands for the line of a summary a kind is counted in: phone, email and custom rules have a line of
    /// their own, every other kind is counted with its category (represented by <see cref="RepresentativeOf"/>).
    /// </summary>
    /// <param name="kind">The kind of data.</param>
    public static FindingKind BucketOf(FindingKind kind) =>
        kind is FindingKind.Phone or FindingKind.Email or FindingKind.Custom ? kind : RepresentativeOf(FindingKinds.CategoryOf(kind));

    /// <summary>Creates the chip of a summary line (see <see cref="BucketOf"/>).</summary>
    /// <param name="bucket">The kind that stands for the line.</param>
    /// <param name="text">The chip text.</param>
    public static KindChip ForBucket(FindingKind bucket, string text) =>
        bucket is FindingKind.Phone or FindingKind.Email or FindingKind.Custom
            ? new KindChip(bucket, text)
            : ForCategory(FindingKinds.CategoryOf(bucket), text);
}
