using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Threading;

namespace Veil.App.Views.Dialogs;

/// <summary>The form of a custom rule. Only focus and the height of the scrolling area are handled here; the logic is in the view model.</summary>
public sealed partial class RuleEditorView : UserControl
{
    // What the dialog needs besides the scrolling area: card padding, title, kind cards, buttons and some air around the card.
    private const double ChromeHeight = 330;
    private const double MinScrollHeight = 160;

    private TopLevel? _topLevel;

    /// <summary>Initializes the form.</summary>
    public RuleEditorView()
    {
        InitializeComponent();
    }

    /// <inheritdoc />
    protected override void OnLoaded(RoutedEventArgs e)
    {
        base.OnLoaded(e);

        _topLevel = TopLevel.GetTopLevel(this);
        if (_topLevel is not null)
        {
            _topLevel.PropertyChanged += OnTopLevelPropertyChanged;
        }

        FitScrollHeight();

        // Posted: the dialog becomes visible in the layout pass that follows. A new rule starts with its name.
        Dispatcher.UIThread.Post(
            () =>
            {
                if (this.FindControl<TextBox>("PART_Name") is { } name)
                {
                    name.Focus();
                    name.SelectAll();
                }
            },
            DispatcherPriority.Input);
    }

    /// <inheritdoc />
    protected override void OnUnloaded(RoutedEventArgs e)
    {
        if (_topLevel is not null)
        {
            _topLevel.PropertyChanged -= OnTopLevelPropertyChanged;
            _topLevel = null;
        }

        base.OnUnloaded(e);
    }

    private void OnTopLevelPropertyChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.Property == TopLevel.ClientSizeProperty)
        {
            FitScrollHeight();
        }
    }

    // The form is taller than a small window, so the part between the kind cards and the buttons scrolls.
    private void FitScrollHeight()
    {
        if (_topLevel is not null && this.FindControl<ScrollViewer>("PART_Scroll") is { } scroll)
        {
            scroll.MaxHeight = Math.Max(MinScrollHeight, _topLevel.ClientSize.Height - ChromeHeight);
        }
    }
}
