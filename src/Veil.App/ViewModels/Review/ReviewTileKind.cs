namespace Veil.App.ViewModels.Review;

/// <summary>What the summary tiles above the table count and filter by.</summary>
public enum ReviewTileKind
{
    /// <summary>Every value.</summary>
    All,

    /// <summary>Phone numbers.</summary>
    Phone,

    /// <summary>Email addresses.</summary>
    Email,

    /// <summary>Identity documents: citizen id, legacy id, passport, tax code, insurance numbers, driver license.</summary>
    Id,

    /// <summary>Bank accounts and payment cards.</summary>
    Finance,

    /// <summary>Birth dates, license plates, IP and MAC addresses and secrets.</summary>
    Other,

    /// <summary>Values of custom rules.</summary>
    Custom,

    /// <summary>Values of medium confidence.</summary>
    MediumConfidence,
}
