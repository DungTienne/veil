using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Threading;

namespace Veil.App.Views.Dialogs;

/// <summary>The dialog that asks for one line of text. Only focus is handled here; the logic is in the view model.</summary>
public sealed partial class PromptDialogView : UserControl
{
    /// <summary>Initializes the dialog.</summary>
    public PromptDialogView()
    {
        InitializeComponent();
    }

    /// <inheritdoc />
    protected override void OnLoaded(RoutedEventArgs e)
    {
        base.OnLoaded(e);

        // Posted: the dialog becomes visible in the layout pass that follows. The initial text is selected so typing replaces it.
        Dispatcher.UIThread.Post(
            () =>
            {
                if (this.FindControl<TextBox>("PART_Input") is { } input)
                {
                    input.Focus();
                    input.SelectAll();
                }
            },
            DispatcherPriority.Input);
    }
}
