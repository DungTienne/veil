using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Threading;

namespace Veil.App.Views.Dialogs;

/// <summary>The dialog that sets the recovery password. Only focus is handled here; the logic is in the view model.</summary>
public sealed partial class RecoveryPasswordDialogView : UserControl
{
    /// <summary>Initializes the dialog.</summary>
    public RecoveryPasswordDialogView()
    {
        InitializeComponent();
    }

    /// <inheritdoc />
    protected override void OnLoaded(RoutedEventArgs e)
    {
        base.OnLoaded(e);

        // Posted: the dialog becomes visible in the layout pass that follows.
        Dispatcher.UIThread.Post(
            () =>
            {
                if (this.FindControl<TextBox>("PART_Password") is { } input)
                {
                    input.Focus();
                }
            },
            DispatcherPriority.Input);
    }
}
