using Veil.App.Services;
using Veil.App.ViewModels;

namespace Veil.App.Tests.ViewModels;

/// <summary>Hand-written navigation fake: records the pages that were requested.</summary>
internal sealed class FakeNavigationService : INavigationService
{
    /// <inheritdoc />
    public event EventHandler<NavKey>? NavigationRequested;

    /// <summary>Gets the requested pages in order.</summary>
    public List<NavKey> Requests { get; } = [];

    /// <inheritdoc />
    public void NavigateTo(NavKey key)
    {
        Requests.Add(key);
        NavigationRequested?.Invoke(this, key);
    }
}
