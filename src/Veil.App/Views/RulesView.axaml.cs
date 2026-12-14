using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using Veil.App.ViewModels.Rules;

namespace Veil.App.Views;

/// <summary>The rules page: the profile in use, the built-in kinds, the custom rules and the allowlist (all logic is in the view model).</summary>
public sealed partial class RulesView : UserControl
{
    /// <summary>Initializes the page.</summary>
    public RulesView()
    {
        InitializeComponent();
    }

    /// <inheritdoc />
    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);

        // The profile in use is read once for the whole app; this only makes sure it is done when the page is first shown.
        if (DataContext is RulesViewModel viewModel)
        {
            _ = viewModel.InitializeAsync();
        }
    }

    // A double tap on a row opens its form; a double tap on the switch or the menu button of the row is not meant for that.
    private void OnRuleRowDoubleTapped(object? sender, TappedEventArgs e)
    {
        if (sender is not Control { DataContext: CustomRuleRowViewModel row } rowControl)
        {
            return;
        }

        if (e.Source is Visual source
            && source.GetSelfAndVisualAncestors().TakeWhile(visual => visual != rowControl).Any(visual => visual is Button or ToggleSwitch))
        {
            return;
        }

        row.EditCommand.Execute(null);
        e.Handled = true;
    }
}
