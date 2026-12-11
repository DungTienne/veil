using Veil.App.ViewModels;

namespace Veil.App.Services;

/// <summary>Relays page navigation requests to the shell view model.</summary>
public sealed class NavigationService : INavigationService
{
    /// <inheritdoc />
    public event EventHandler<NavKey>? NavigationRequested;

    /// <inheritdoc />
    public void NavigateTo(NavKey key) => NavigationRequested?.Invoke(this, key);
}
