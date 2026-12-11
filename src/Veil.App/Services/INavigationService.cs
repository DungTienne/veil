using Veil.App.ViewModels;

namespace Veil.App.Services;

/// <summary>Lets a page ask the shell to show another page.</summary>
public interface INavigationService
{
    /// <summary>Raised when a page asks to be shown; the shell reacts to it.</summary>
    event EventHandler<NavKey>? NavigationRequested;

    /// <summary>Asks the shell to show a page.</summary>
    /// <param name="key">The page to show.</param>
    void NavigateTo(NavKey key);
}
