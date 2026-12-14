namespace Veil.App.ViewModels.Review;

/// <summary>Which confidence levels the table shows.</summary>
public enum ReviewConfidenceFilter
{
    /// <summary>Every value.</summary>
    Any,

    /// <summary>Only values of high confidence.</summary>
    High,

    /// <summary>Only values of medium confidence.</summary>
    Medium,
}
