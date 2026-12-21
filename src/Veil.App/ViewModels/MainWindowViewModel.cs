using CommunityToolkit.Mvvm.ComponentModel;
using Microsoft.Extensions.DependencyInjection;
using Veil.App.Resources;
using Veil.App.Services;
using Veil.App.ViewModels.Restore;
using Veil.App.ViewModels.Rules;
using Veil.App.ViewModels.Settings;

namespace Veil.App.ViewModels;

/// <summary>Shell view model: owns the navigation rail and the page shown in the content area.</summary>
public sealed partial class MainWindowViewModel : ViewModelBase
{
    private readonly IServiceProvider _services;
    private readonly Dictionary<NavKey, ViewModelBase> _pages = [];

    /// <summary>Initializes the shell and opens the default page (clean files).</summary>
    public MainWindowViewModel(IServiceProvider services, INavigationService navigation, DialogHostViewModel dialog)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(navigation);
        ArgumentNullException.ThrowIfNull(dialog);
        _services = services;
        Dialog = dialog;

        NavItems =
        [
            new NavItem(NavKey.CleanFiles, Strings.Shell_CleanFiles_NavItem, "broom"),
            new NavItem(NavKey.PasteText, Strings.Shell_PasteText_NavItem, "clipboard_paste"),
            new NavItem(NavKey.Restore, Strings.Shell_Restore_NavItem, "arrow_counterclockwise"),
            new NavItem(NavKey.Rules, Strings.Shell_Rules_NavItem, "options"),
            new NavItem(NavKey.Compare, Strings.Shell_Compare_NavItem, "branch_compare", IsVisible: false),
            new NavItem(NavKey.Settings, Strings.Shell_Settings_NavItem, "settings", IsFooter: true),
        ];

        SelectedItem = NavItems[0];

        // The shell lives as long as the app, so the subscription is never removed.
        navigation.NavigationRequested += (_, key) => Select(key);
    }

    /// <summary>Gets the state of the dialog overlay that covers the window.</summary>
    public DialogHostViewModel Dialog { get; }

    /// <summary>Gets all rail entries, including hidden ones.</summary>
    public IReadOnlyList<NavItem> NavItems { get; }

    /// <summary>Gets or sets the selected rail entry; changing it switches <see cref="CurrentPage"/>.</summary>
    [ObservableProperty]
    public partial NavItem? SelectedItem { get; set; }

    /// <summary>Gets the page view model shown in the content area.</summary>
    [ObservableProperty]
    public partial ViewModelBase? CurrentPage { get; private set; }

    private void Select(NavKey key) => SelectedItem = NavItems.FirstOrDefault(item => item.Key == key) ?? SelectedItem;

    partial void OnSelectedItemChanged(NavItem? value)
    {
        if (value is not null)
        {
            CurrentPage = GetPage(value.Key);
        }
    }

    // Each page is created once through DI and kept, so its state survives switching back and forth.
    private ViewModelBase GetPage(NavKey key)
    {
        if (!_pages.TryGetValue(key, out var page))
        {
            page = key switch
            {
                NavKey.CleanFiles => _services.GetRequiredService<CleanFilesViewModel>(),
                NavKey.PasteText => _services.GetRequiredService<PasteTextViewModel>(),
                NavKey.Restore => _services.GetRequiredService<RestoreViewModel>(),
                NavKey.Rules => _services.GetRequiredService<RulesViewModel>(),
                NavKey.Settings => _services.GetRequiredService<SettingsViewModel>(),
                _ => throw new ArgumentOutOfRangeException(nameof(key), key, "No page is registered for this key."),
            };
            _pages[key] = page;
        }

        return page;
    }
}
