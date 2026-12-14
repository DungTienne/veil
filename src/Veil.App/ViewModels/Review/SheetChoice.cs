namespace Veil.App.ViewModels.Review;

/// <summary>One entry of the sheet filter list.</summary>
/// <param name="Name">The name of the sheet, or null for "every sheet".</param>
/// <param name="Text">The text of the entry.</param>
public sealed record SheetChoice(string? Name, string Text)
{
    /// <inheritdoc />
    public override string ToString() => Text; // The text a screen reader reads for the selected item.
}
