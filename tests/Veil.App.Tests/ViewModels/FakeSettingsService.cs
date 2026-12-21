using Veil.App.Services;
using Veil.Core.Profiles;

namespace Veil.App.Tests.ViewModels;

/// <summary>An in-memory settings service: applies each change at once, counts the updates and can be told to fail.</summary>
internal sealed class FakeSettingsService(AppSettings? initial = null) : ISettingsService
{
    /// <inheritdoc />
    public event EventHandler<SettingsChangedEventArgs>? Changed;

    /// <inheritdoc />
    public AppSettings Current { get; private set; } = initial ?? AppSettings.Default;

    /// <summary>Gets how many updates were asked for.</summary>
    public int UpdateCalls { get; private set; }

    /// <summary>Gets or sets a value indicating whether an update fails (returns false) and changes nothing.</summary>
    public bool FailsToSave { get; set; }

    /// <inheritdoc />
    public Task InitializeAsync(CancellationToken ct = default) => Task.CompletedTask;

    /// <inheritdoc />
    public Task<bool> UpdateAsync(Func<AppSettings, AppSettings> change, CancellationToken ct = default)
    {
        UpdateCalls++;
        if (FailsToSave)
        {
            return Task.FromResult(false);
        }

        AppSettings old = Current;
        Current = change(old);
        if (Current != old)
        {
            Changed?.Invoke(this, new SettingsChangedEventArgs(old, Current));
        }

        return Task.FromResult(true);
    }
}
