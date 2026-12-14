using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Veil.Core.Profiles;

/// <summary>Reads and writes <see cref="AppSettings"/> as a JSON file.</summary>
public sealed partial class SettingsStore : IDisposable
{
    private readonly string _path;
    private readonly ILogger<SettingsStore> _logger;

    // Saving and read-modify-write updates take turns, so two callers never overwrite each other's change.
    private readonly SemaphoreSlim _gate = new(1, 1);

    /// <summary>Creates a store for the settings file at <paramref name="path"/>.</summary>
    /// <param name="path">Full path of the settings file (the folder is created when saving).</param>
    /// <param name="logger">Optional logger; only file names and error kinds are logged.</param>
    public SettingsStore(string path, ILogger<SettingsStore>? logger = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);

        _path = path;
        _logger = logger ?? NullLogger<SettingsStore>.Instance;
    }

    /// <summary>Releases the lock that serializes saves and updates.</summary>
    public void Dispose() => _gate.Dispose();

    /// <summary>
    /// Loads the settings. A missing file, a damaged file, or a file written by a newer version all give
    /// <see cref="AppSettings.Default"/>; none of them throws.
    /// </summary>
    /// <param name="cancellationToken">Cancels the read.</param>
    public async Task<AppSettings> LoadAsync(CancellationToken cancellationToken = default)
    {
        byte[] content;
        try
        {
            content = await File.ReadAllBytesAsync(_path, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is FileNotFoundException or DirectoryNotFoundException)
        {
            return AppSettings.Default;
        }

        var status = ProfileJson.TryRead(content, ProfileJson.SettingsTypeInfo, AppSettings.CurrentSchemaVersion, out var settings);
        if (status != JsonReadStatus.Ok)
        {
            var fileName = Path.GetFileName(_path);
            LogSettingsUnusable(fileName, status);
            return AppSettings.Default;
        }

        return settings!;
    }

    /// <summary>Saves the settings atomically (temporary file, then move over the old file).</summary>
    /// <param name="settings">The settings to save.</param>
    /// <param name="cancellationToken">Cancels the write; no partial file is left behind.</param>
    public async Task SaveAsync(AppSettings settings, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(settings);

        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            await WriteAsync(settings, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>
    /// Loads the settings, changes them and saves the result as one step. Calls take turns, so concurrent updates
    /// do not lose each other's changes.
    /// </summary>
    /// <param name="update">Returns the new settings for the current ones; runs while other saves and updates wait.</param>
    /// <param name="cancellationToken">Cancels the wait, the read or the write; no partial file is left behind.</param>
    /// <returns>The settings that were saved.</returns>
    public async Task<AppSettings> UpdateAsync(Func<AppSettings, AppSettings> update, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(update);

        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var current = await LoadAsync(cancellationToken).ConfigureAwait(false);
            var updated = update(current) ?? throw new InvalidOperationException("The update must return settings.");
            await WriteAsync(updated, cancellationToken).ConfigureAwait(false);
            return updated with { SchemaVersion = AppSettings.CurrentSchemaVersion };
        }
        finally
        {
            _gate.Release();
        }
    }

    private async Task WriteAsync(AppSettings settings, CancellationToken cancellationToken)
    {
        var content = ProfileJson.Serialize(settings with { SchemaVersion = AppSettings.CurrentSchemaVersion }, ProfileJson.SettingsTypeInfo);
        await AtomicFile.WriteAllBytesAsync(_path, content, cancellationToken).ConfigureAwait(false);
    }

    // Logs the file name and the reason only; the content of the file is never logged.
    [LoggerMessage(Level = LogLevel.Warning, Message = "Settings file {FileName} is unusable ({Status}); using defaults")]
    private partial void LogSettingsUnusable(string fileName, JsonReadStatus status);
}
