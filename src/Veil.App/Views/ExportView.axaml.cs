using System.ComponentModel;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Veil.App.ViewModels.Export;

namespace Veil.App.Views;

/// <summary>
/// The export screen: options, progress and result of the export. All logic is in the view model; this class only handles
/// the keyboard and the focus of the overlay that lists the findings that are left (Esc closes it, the close button gets
/// the focus when it opens and the previous focus returns when it closes).
/// </summary>
public sealed partial class ExportView : UserControl
{
    private ExportViewModel? _viewModel;
    private IInputElement? _previousFocus;

    /// <summary>Initializes the screen.</summary>
    public ExportView()
    {
        InitializeComponent();

        // Tunnel: Esc must close the overlay whichever control has the focus, before that control handles the key itself.
        AddHandler(KeyDownEvent, OnPreviewKeyDown, RoutingStrategies.Tunnel);
    }

    /// <inheritdoc />
    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);

        if (_viewModel is not null)
        {
            _viewModel.PropertyChanged -= OnViewModelPropertyChanged;
        }

        _viewModel = DataContext as ExportViewModel;
        if (_viewModel is not null)
        {
            _viewModel.PropertyChanged += OnViewModelPropertyChanged;
        }
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(ExportViewModel.IsRemainingOpen) || _viewModel is null)
        {
            return;
        }

        if (_viewModel.IsRemainingOpen)
        {
            _previousFocus = TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement();

            // Posted: the overlay becomes visible in the layout pass that follows this change.
            Dispatcher.UIThread.Post(() => RemainingCloseButton.Focus(), DispatcherPriority.Input);
        }
        else
        {
            if (_previousFocus is Control { IsEffectivelyVisible: true } previous)
            {
                previous.Focus();
            }

            _previousFocus = null;
        }
    }

    private void OnPreviewKeyDown(object? sender, KeyEventArgs e)
    {
        if (_viewModel is { IsRemainingOpen: true } && e.Key == Key.Escape && e.KeyModifiers == KeyModifiers.None)
        {
            _viewModel.CloseRemainingCommand.Execute(null);
            e.Handled = true;
        }
    }
}
