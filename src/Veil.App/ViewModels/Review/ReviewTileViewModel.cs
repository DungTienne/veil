using CommunityToolkit.Mvvm.ComponentModel;

namespace Veil.App.ViewModels.Review;

/// <summary>One summary tile: how many values of a group there are; the active tile filters the table.</summary>
public sealed partial class ReviewTileViewModel : ObservableObject
{
    /// <summary>Initializes a tile.</summary>
    /// <param name="kind">What the tile counts.</param>
    /// <param name="label">The caption under the number.</param>
    /// <param name="iconName">The icon name; the view resolves the <c>Icon.&lt;name&gt;.regular</c> resource.</param>
    /// <param name="count">The number of values.</param>
    internal ReviewTileViewModel(ReviewTileKind kind, string label, string iconName, int count)
    {
        Kind = kind;
        Label = label;
        IconName = iconName;
        Count = count;
        CountText = FileSizeFormatter.FormatCount(count);
    }

    /// <summary>Gets what the tile counts.</summary>
    public ReviewTileKind Kind { get; }

    /// <summary>Gets the caption under the number.</summary>
    public string Label { get; }

    /// <summary>Gets the icon name.</summary>
    public string IconName { get; }

    /// <summary>Gets the number of values.</summary>
    public int Count { get; }

    /// <summary>Gets the number with the thousands separator.</summary>
    public string CountText { get; }

    /// <summary>Gets a value indicating whether the tile is the one that filters the table.</summary>
    [ObservableProperty]
    public partial bool IsActive { get; internal set; }
}
