using Veil.Core.Profiles;

namespace Veil.App.Services;

/// <summary>
/// Holds the application settings the whole app uses and is the one place that changes them, so the screens always agree.
/// A change is saved before it becomes <see cref="Current"/>; when saving fails nothing changes. Events are raised on the UI thread.
/// </summary>
public interface ISettingsService
{
    /// <summary>Occurs after the settings changed (and were saved).</summary>
    event EventHandler<SettingsChangedEventArgs>? Changed;

    /// <summary>Gets the settings in use. Until <see cref="InitializeAsync"/> is done (and when it was not seeded) they are the defaults.</summary>
    AppSettings Current { get; }

    /// <summary>
    /// Reads the settings file. Safe to call again and from several places: later calls wait for the first. A missing or unusable
    /// file gives the defaults. Does nothing when the service was created with the settings already read.
    /// </summary>
    /// <param name="ct">Cancels the wait of this caller (the work itself goes on).</param>
    Task InitializeAsync(CancellationToken ct = default);

    /// <summary>Changes the settings and saves them at once. Updates take turns, so none is lost.</summary>
    /// <param name="change">Returns the new settings for the current ones; runs while other updates wait.</param>
    /// <param name="ct">Cancels the update; nothing is changed then.</param>
    /// <returns>True when the settings were saved (or the change left them as they are); false when saving failed and <see cref="Current"/> stays as it was.</returns>
    Task<bool> UpdateAsync(Func<AppSettings, AppSettings> change, CancellationToken ct = default);
}
