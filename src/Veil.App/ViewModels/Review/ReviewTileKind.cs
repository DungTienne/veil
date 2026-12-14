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

    /// <summary>Citizen and legacy identity numbers.</summary>
    Id,

    /// <summary>Values of custom rules.</summary>
    Custom,

    /// <summary>Values of medium confidence.</summary>
    MediumConfidence,
}
