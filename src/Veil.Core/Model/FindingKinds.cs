namespace Veil.Core.Model;

/// <summary>Facts about <see cref="FindingKind"/> values that the detectors, profiles and UI share.</summary>
public static class FindingKinds
{
    /// <summary>The kinds that have a built-in detector, in the order they are shown and stored in a default profile.</summary>
    public static IReadOnlyList<FindingKind> BuiltInOrder { get; } =
    [
        FindingKind.Phone,
        FindingKind.Email,
        FindingKind.CitizenId,
        FindingKind.LegacyId,
        FindingKind.Passport,
        FindingKind.DriverLicense,
        FindingKind.TaxCode,
        FindingKind.SocialInsurance,
        FindingKind.HealthInsurance,
        FindingKind.BankAccount,
        FindingKind.PaymentCard,
        FindingKind.DateOfBirth,
        FindingKind.LicensePlate,
        FindingKind.IpAddress,
        FindingKind.MacAddress,
        FindingKind.Secret,
    ];

    /// <summary>Gets the category a kind belongs to.</summary>
    /// <param name="kind">The kind of data.</param>
    /// <returns>The category used for grouping and coloring.</returns>
    public static FindingCategory CategoryOf(FindingKind kind) => kind switch
    {
        FindingKind.Phone or FindingKind.Email => FindingCategory.Contact,
        FindingKind.CitizenId
            or FindingKind.LegacyId
            or FindingKind.TaxCode
            or FindingKind.Passport
            or FindingKind.SocialInsurance
            or FindingKind.HealthInsurance
            or FindingKind.DriverLicense => FindingCategory.Identity,
        FindingKind.BankAccount or FindingKind.PaymentCard => FindingCategory.Finance,
        FindingKind.DateOfBirth
            or FindingKind.LicensePlate
            or FindingKind.IpAddress
            or FindingKind.MacAddress
            or FindingKind.Secret => FindingCategory.Other,
        _ => FindingCategory.Custom,
    };

    /// <summary>
    /// Tells whether values of a kind are compared by their digits only, so that spacing and separators do not matter
    /// (this also drives searching a review list by digits).
    /// </summary>
    /// <param name="kind">The kind of data.</param>
    /// <returns><see langword="true"/> for kinds that are numbers.</returns>
    public static bool IsNumeric(FindingKind kind) => kind
        is FindingKind.Phone
        or FindingKind.CitizenId
        or FindingKind.LegacyId
        or FindingKind.TaxCode
        or FindingKind.SocialInsurance
        or FindingKind.DriverLicense
        or FindingKind.BankAccount
        or FindingKind.PaymentCard;
}
