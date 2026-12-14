using Avalonia;
using Avalonia.Controls;

namespace Veil.App.Views;

/// <summary>
/// The review screen: values found in the scanned files, with filters, a detail pane and the decisions. All logic is in
/// the view model; this class only switches the layout by the width of the window.
/// </summary>
public sealed partial class ReviewView : UserControl
{
    // ui-design section 3: three panes from a window width of 1520; the navigation rail takes 76 of it.
    private const double WideWindowWidth = 1520;
    private const double RailWidth = 76;

    /// <summary>Initializes the screen.</summary>
    public ReviewView() => InitializeComponent();

    /// <summary>Tells whether the layout is the narrow one (file pane as a drop-down, no "where" column, slimmer detail pane).</summary>
    /// <param name="viewWidth">The width of the screen (the window without the navigation rail).</param>
    /// <returns>True when the window is narrower than 1520.</returns>
    internal static bool IsNarrow(double viewWidth) => viewWidth + RailWidth < WideWindowWidth;

    /// <inheritdoc />
    protected override void OnSizeChanged(SizeChangedEventArgs e)
    {
        base.OnSizeChanged(e);
        Root.Classes.Set("narrow", IsNarrow(e.NewSize.Width));
    }
}
