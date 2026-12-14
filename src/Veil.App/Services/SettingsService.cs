using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Veil.Core.Profiles;

namespace Veil.App.Services;

/// <summary>
/// The one place that holds and changes <see cref="AppSettings"/>. Every update takes its turn (one at a time), saves before it
/// changes <see cref="Current"/> and reports whether it worked. Settings values are never logged, only that an operation failed.
/// </summary>
/// <remarks>
/// Threading: events are raised on the <see cref="SynchronizationContext"/> that was current when the service was created
/// (the UI thread in the app), at once when the update already runs there. Without a context (unit tests) they are raised on
/// the calling thread.
/// </remarks>
public sealed partial class SettingsService : ISettingsService, IDisposable
{
    private readonly SettingsStore _store;
    private readonly ILogger<SettingsService> _logger;
    private readonly SynchronizationContext? _uiContext;
    private readonly Lazy<Task> _initialization;

    // Updates take turns.
    private readonly SemaphoreSlim _gate = new(1, 1);

    private volatile AppSettings _current;

    /// <summary>Initializes the service.</summary>
    /// <param name="store">Reads and writes the settings file.</param>
    /// <param name="initial">The settings that were read already (the app reads them before the window opens); null reads the file in <see cref="InitializeAsync"/>.</param>
    /// <param name="logger">Receives operation names only.</param>
    public SettingsService(SettingsStore store, AppSettings? initial = null, ILogger<SettingsService>? logger = null)
        : this(store, initial, logger, SynchronizationContext.Current)
    {
    }

    /// <summary>Initializes the service with an explicit UI context (tests pass null to raise events on the calling thread).</summary>
    /// <param name="store">Reads and writes the settings file.</param>
    /// <param name="initial">The settings that were read already, or null to read the file in <see cref="InitializeAsync"/>.</param>
    /// <param name="logger">Receives operation names only.</param>
    /// <param name="uiContext">Where events are raised; null raises them on the calling thread.</param>
    internal SettingsService(SettingsStore store, AppSettings? initial, ILogger<SettingsService>? logger, SynchronizationContext? uiContext)
    {
        ArgumentNullException.ThrowIfNull(store);

        _store = store;
        _logger = logger ?? NullLogger<SettingsService>.Instance;
        _uiContext = uiContext;
        _current = initial ?? AppSettings.Default;
        _initialization = new Lazy<Task>(initial is null ? InitializeCoreAsync : () => Task.CompletedTask);
    }

    /// <inheritdoc />
    public event EventHandler<SettingsChangedEventArgs>? Changed;

    /// <inheritdoc />
    public AppSettings Current => _current;

    /// <inheritdoc />
    public Task InitializeAsync(CancellationToken ct = default) => _initialization.Value.WaitAsync(ct);

    /// <inheritdoc />
    public async Task<bool> UpdateAsync(Func<AppSettings, AppSettings> change, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(change);

        await InitializeAsync(ct);
        await _gate.WaitAsync(ct);
        try
        {
            AppSettings old = _current;
            AppSettings updated = (change(old) ?? throw new InvalidOperationException("The change must return settings."))
                with
            { SchemaVersion = AppSettings.CurrentSchemaVersion };
            if (updated == old)
            {
                return true;
            }

            await _store.SaveAsync(updated, ct);
            _current = updated;
            RaiseChanged(old, updated);
            return true;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // The old settings stay in use: the screen shows what is really saved.
            LogSaveFailed(exception);
            return false;
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <inheritdoc />
    public void Dispose() => _gate.Dispose();

    private async Task InitializeCoreAsync()
    {
        try
        {
            _current = await _store.LoadAsync();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            LogLoadFailed(exception);
        }
    }

    private void RaiseChanged(AppSettings old, AppSettings updated)
    {
        var args = new SettingsChangedEventArgs(old, updated);
        if (_uiContext is null || SynchronizationContext.Current == _uiContext)
        {
            Changed?.Invoke(this, args);
        }
        else
        {
            _uiContext.Post(_ => Changed?.Invoke(this, args), null);
        }
    }

    // Log messages carry no settings values (they can hold paths of the user).
    [LoggerMessage(Level = LogLevel.Warning, Message = "Saving the settings failed; the old settings stay in use")]
    private partial void LogSaveFailed(Exception exception);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Reading the settings failed; using the defaults")]
    private partial void LogLoadFailed(Exception exception);
}
