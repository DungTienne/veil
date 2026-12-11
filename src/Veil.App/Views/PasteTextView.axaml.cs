using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Veil.App.ViewModels;

namespace Veil.App.Views;

/// <summary>The paste text page: original and cleaned text side by side (all logic is in the view model).</summary>
public sealed partial class PasteTextView : UserControl
{
    /// <summary>Initializes the page.</summary>
    public PasteTextView()
    {
        InitializeComponent();

        // The multi-line TextBox would otherwise consume Ctrl+Enter as a line break before the KeyBinding sees it.
        InputBox.AddHandler(KeyDownEvent, OnInputKeyDown, RoutingStrategies.Tunnel);
    }

    private void OnInputKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && e.KeyModifiers == KeyModifiers.Control && DataContext is PasteTextViewModel viewModel)
        {
            viewModel.CleanNowCommand.Execute(null);
            e.Handled = true;
        }
    }
}
