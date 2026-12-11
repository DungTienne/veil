using Avalonia.Controls;
using Veil.App.ViewModels;

namespace Veil.App.Views;

/// <summary>Application shell: title bar, navigation rail and content area.</summary>
public sealed partial class MainWindow : Window
{
    /// <summary>Initializes the window without a view model (XAML previewer).</summary>
    public MainWindow()
    {
        InitializeComponent();
    }

    /// <summary>Initializes the window with its view model, resolved from DI.</summary>
    public MainWindow(MainWindowViewModel viewModel)
        : this()
    {
        ArgumentNullException.ThrowIfNull(viewModel);
        DataContext = viewModel;
    }
}
