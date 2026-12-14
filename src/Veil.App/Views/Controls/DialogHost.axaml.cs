using System.ComponentModel;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Veil.App.ViewModels;

namespace Veil.App.Views.Controls;

/// <summary>
/// The dialog overlay of the main window (see <see cref="DialogHostViewModel"/>). Esc closes the dialog, Enter chooses the
/// primary button; the primary button gets the focus when the dialog opens and the previous focus returns when it closes.
/// </summary>
public sealed partial class DialogHost : UserControl
{
    private DialogHostViewModel? _viewModel;
    private IInputElement? _previousFocus;

    /// <summary>Initializes the overlay.</summary>
    public DialogHost()
    {
        InitializeComponent();

        // Tunnel: Esc and Enter must work whichever button has the focus, before the button handles the key itself.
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

        _viewModel = DataContext as DialogHostViewModel;
        if (_viewModel is not null)
        {
            _viewModel.PropertyChanged += OnViewModelPropertyChanged;
        }
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(DialogHostViewModel.IsOpen) || _viewModel is null)
        {
            return;
        }

        if (_viewModel.IsOpen)
        {
            _previousFocus = TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement();
            DialogHostViewModel viewModel = _viewModel;

            // Posted: the overlay becomes visible in the layout pass that follows this change. A content dialog focuses its own field.
            Dispatcher.UIThread.Post(
                () =>
                {
                    if (!viewModel.HasContent)
                    {
                        this.FindControl<Button>("PART_PrimaryButton")?.Focus();
                    }
                },
                DispatcherPriority.Input);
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
        if (_viewModel is not { IsOpen: true } || e.KeyModifiers != KeyModifiers.None)
        {
            return;
        }

        switch (e.Key)
        {
            case Key.Escape:
                _viewModel.CloseCommand.Execute(null);
                e.Handled = true;
                break;
            case Key.Enter:
                // A multi-line field needs Enter for new lines.
                if (TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement() is TextBox { AcceptsReturn: true })
                {
                    break;
                }

                _viewModel.ConfirmCommand.Execute(null);
                e.Handled = true;
                break;
            default:
                break;
        }
    }
}
