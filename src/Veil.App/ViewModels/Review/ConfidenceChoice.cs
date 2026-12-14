namespace Veil.App.ViewModels.Review;

/// <summary>One entry of the confidence filter list.</summary>
/// <param name="Filter">The filter the entry selects.</param>
/// <param name="Text">The localized name of the entry.</param>
public sealed record ConfidenceChoice(ReviewConfidenceFilter Filter, string Text)
{
    /// <inheritdoc />
    public override string ToString() => Text; // The text a screen reader reads for the selected item.
}
