using System.Globalization;
using System.Text;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Veil.App.Resources;
using Veil.Core.Model;
using Veil.Core.Profiles;

namespace Veil.App.Services;

/// <summary>
/// The one place that knows which profile the app uses and changes profiles on disk. Every operation takes its turn
/// (one at a time), saves before it changes <see cref="Current"/>, and returns a <see cref="ProfileOperationResult"/>; when it
/// fails nothing changes. Profile content (rule names, values) is never logged, only operation names and error codes.
/// </summary>
/// <remarks>
/// Threading: events are raised on the <see cref="SynchronizationContext"/> that was current when the service was created
/// (the UI thread in the app), at once when the operation already runs there. Without a context (unit tests) they are
/// raised on the calling thread.
/// </remarks>
public sealed partial class ActiveProfileService : IActiveProfileService, IDisposable
{
    private static readonly CompositeFormat _duplicateNameFormat = CompositeFormat.Parse(Strings.Profile_Duplicate_Name_Format);
    private static readonly CompositeFormat _duplicateNumberedFormat = CompositeFormat.Parse(Strings.Profile_Duplicate_NameNumbered_Format);

    private readonly ProfileStore _profiles;
    private readonly ISettingsService _settings;
    private readonly ILogger<ActiveProfileService> _logger;
    private readonly SynchronizationContext? _uiContext;
    private readonly Lazy<Task> _initialization;

    // Operations take turns.
    private readonly SemaphoreSlim _gate = new(1, 1);

    private volatile Profile _current;
    private volatile IReadOnlyList<string> _names;
    private volatile ProfileUpgradeNotice? _pendingUpgrade;

    /// <summary>Initializes the service; call <see cref="InitializeAsync"/> to read the profiles.</summary>
    /// <param name="profiles">Keeps the profile files.</param>
    /// <param name="settings">Remembers the profile used last.</param>
    /// <param name="logger">Receives operation names and error codes only.</param>
    public ActiveProfileService(ProfileStore profiles, ISettingsService settings, ILogger<ActiveProfileService>? logger = null)
        : this(profiles, settings, logger, SynchronizationContext.Current)
    {
    }

    /// <summary>Initializes the service with an explicit UI context (tests pass null to raise events on the calling thread).</summary>
    /// <param name="profiles">Keeps the profile files.</param>
    /// <param name="settings">Remembers the profile used last.</param>
    /// <param name="logger">Receives operation names and error codes only.</param>
    /// <param name="uiContext">Where events are raised; null raises them on the calling thread.</param>
    internal ActiveProfileService(
        ProfileStore profiles,
        ISettingsService settings,
        ILogger<ActiveProfileService>? logger,
        SynchronizationContext? uiContext)
    {
        ArgumentNullException.ThrowIfNull(profiles);
        ArgumentNullException.ThrowIfNull(settings);

        _profiles = profiles;
        _settings = settings;
        _logger = logger ?? NullLogger<ActiveProfileService>.Instance;
        _uiContext = uiContext;
        _initialization = new Lazy<Task>(InitializeCoreAsync);

        // Until the stores are read the built-in default profile is in use.
        _current = DefaultProfile.Create(Strings.Profile_Default_Name);
        _names = [_current.Name];
    }

    /// <inheritdoc />
    public event EventHandler<ProfileChangedEventArgs>? CurrentChanged;

    /// <inheritdoc />
    public event EventHandler? NamesChanged;

    /// <inheritdoc />
    public event EventHandler? PendingUpgradeChanged;

    /// <inheritdoc />
    public ProfileUpgradeNotice? PendingUpgrade => _pendingUpgrade;

    /// <inheritdoc />
    public Profile Current => _current;

    /// <inheritdoc />
    public IReadOnlyList<string> Names => _names;

    /// <inheritdoc />
    public Task InitializeAsync(CancellationToken ct = default) => _initialization.Value.WaitAsync(ct);

    /// <inheritdoc />
    public void DismissUpgrade() => SetPendingUpgrade(null);

    /// <inheritdoc />
    public Task<ProfileOperationResult> SelectAsync(string name, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(name);
        return RunAsync("Select", async () =>
        {
            ProfileLoadResult loaded = await _profiles.LoadAsync(name, ct);
            if (loaded.Profile is not { } profile)
            {
                return Fail(loaded.Error!.Value);
            }

            if (!string.Equals(profile.Name, _current.Name, StringComparison.OrdinalIgnoreCase))
            {
                NoteUpgrade(loaded);
                await ActivateAsync(profile, ProfileChangeReason.Selected, ProfileChangeOrigin.Editor);
            }

            return Success(profile.Name);
        }, ct);
    }

    /// <inheritdoc />
    public Task<ProfileOperationResult> UpdateAsync(Func<Profile, Profile> change, CancellationToken ct = default) =>
        UpdateAsync(change, ProfileChangeOrigin.Editor, profileName: null, ct);

    /// <inheritdoc />
    public Task<ProfileOperationResult> UpdateAsync(Func<Profile, Profile> change, ProfileChangeOrigin origin, string? profileName, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(change);
        return RunAsync("Update", async () =>
        {
            Profile target = _current;
            bool isCurrent = profileName is null || string.Equals(profileName, target.Name, StringComparison.OrdinalIgnoreCase);
            if (!isCurrent)
            {
                ProfileLoadResult loaded = await _profiles.LoadAsync(profileName!, ct);
                if (loaded.Profile is null)
                {
                    return Fail(loaded.Error!.Value);
                }

                target = loaded.Profile;
            }

            Profile updated = change(target);
            ProfileOperationResult saved = await _profiles.SaveAsync(updated, target.Name, ct);
            if (!saved.IsSuccess)
            {
                return saved;
            }

            updated = updated with { Name = saved.Name! };
            bool renamed = !string.Equals(updated.Name, target.Name, StringComparison.Ordinal);
            if (renamed)
            {
                await RefreshNamesAsync(ct);
            }

            if (isCurrent)
            {
                _current = updated;
                if (renamed)
                {
                    await RememberAsync(updated.Name);
                }

                RaiseCurrentChanged(updated, ProfileChangeReason.Edited, origin);
            }

            return Success(updated.Name);
        }, ct);
    }

    /// <inheritdoc />
    public Task<ProfileOperationResult> CreateAsync(string name, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(name);
        return RunAsync("Create", async () =>
        {
            Profile created = DefaultProfile.Create(name.Trim());
            ProfileOperationResult saved = await _profiles.SaveAsync(created, previousName: null, ct);
            if (!saved.IsSuccess)
            {
                return saved;
            }

            created = created with { Name = saved.Name! };
            await RefreshNamesAsync(ct);
            await ActivateAsync(created, ProfileChangeReason.Selected, ProfileChangeOrigin.Editor);
            return Success(created.Name);
        }, ct);
    }

    /// <inheritdoc />
    public Task<ProfileOperationResult> RenameAsync(string newName, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(newName);
        return RunAsync("Rename", async () =>
        {
            Profile previous = _current;
            Profile renamed = previous with { Name = newName.Trim() };
            if (string.Equals(renamed.Name, previous.Name, StringComparison.Ordinal))
            {
                return renamed.Name.Length == 0 ? Fail(ProfileErrorCode.InvalidName) : Success(previous.Name);
            }

            ProfileOperationResult saved = await _profiles.SaveAsync(renamed, previous.Name, ct);
            if (!saved.IsSuccess)
            {
                return saved;
            }

            renamed = renamed with { Name = saved.Name! };
            await RefreshNamesAsync(ct);
            _current = renamed;
            await RememberAsync(renamed.Name);
            RaiseCurrentChanged(renamed, ProfileChangeReason.Edited, ProfileChangeOrigin.Editor);
            return Success(renamed.Name);
        }, ct);
    }

    /// <inheritdoc />
    public Task<ProfileOperationResult> DuplicateAsync(CancellationToken ct = default) =>
        RunAsync("Duplicate", async () =>
        {
            Profile source = _current;
            Profile copy = source with { Name = UniqueCopyName(source.Name) };
            ProfileOperationResult saved = await _profiles.SaveAsync(copy, previousName: null, ct);
            if (!saved.IsSuccess)
            {
                return saved;
            }

            copy = copy with { Name = saved.Name! };
            await RefreshNamesAsync(ct);
            await ActivateAsync(copy, ProfileChangeReason.Selected, ProfileChangeOrigin.Editor);
            return Success(copy.Name);
        }, ct);

    /// <inheritdoc />
    public Task<ProfileOperationResult> DeleteAsync(CancellationToken ct = default) =>
        RunAsync("Delete", async () =>
        {
            string deletedName = _current.Name;
            ProfileOperationResult deleted = await _profiles.DeleteAsync(deletedName, ct);
            if (!deleted.IsSuccess)
            {
                return deleted;
            }

            // The store creates the default profile again when nothing is left, so the list is never empty here.
            await RefreshNamesAsync(ct);
            Profile? next = null;
            if (_names.Count > 0)
            {
                ProfileLoadResult nextLoaded = await _profiles.LoadAsync(_names[0], ct);
                NoteUpgrade(nextLoaded);
                next = nextLoaded.Profile;
            }

            await ActivateAsync(next ?? DefaultProfile.Create(Strings.Profile_Default_Name), ProfileChangeReason.Selected, ProfileChangeOrigin.Editor);
            return Success(deletedName);
        }, ct);

    /// <inheritdoc />
    public Task<ProfileOperationResult> ImportAsync(string path, CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        return RunAsync("Import", async () =>
        {
            ProfileOperationResult imported = await _profiles.ImportAsync(path, ct);
            if (!imported.IsSuccess)
            {
                return imported;
            }

            ProfileLoadResult loaded = await _profiles.LoadAsync(imported.Name!, ct);
            if (loaded.Profile is null)
            {
                return Fail(loaded.Error!.Value);
            }

            await RefreshNamesAsync(ct);
            await ActivateAsync(loaded.Profile, ProfileChangeReason.Selected, ProfileChangeOrigin.Editor);
            return new ProfileOperationResult(loaded.Profile.Name, null, imported.AddedBuiltInKinds);
        }, ct);
    }

    /// <inheritdoc />
    public Task<ProfileOperationResult> ExportAsync(string path, CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        return RunAsync("Export", () => _profiles.ExportAsync(_current.Name, path, ct), ct);
    }

    /// <inheritdoc />
    public Task<ProfileOperationResult> RestoreDefaultAsync(CancellationToken ct = default) =>
        RunAsync("RestoreDefault", async () =>
        {
            ProfileOperationResult restored = await _profiles.RestoreDefaultAsync(ct);
            if (!restored.IsSuccess)
            {
                return restored;
            }

            await RefreshNamesAsync(ct);
            if (string.Equals(restored.Name, _current.Name, StringComparison.OrdinalIgnoreCase))
            {
                ProfileLoadResult loaded = await _profiles.LoadAsync(restored.Name!, ct);
                if (loaded.Profile is { } profile)
                {
                    _current = profile;
                    RaiseCurrentChanged(profile, ProfileChangeReason.Edited, ProfileChangeOrigin.Editor);
                }
            }

            return restored;
        }, ct);

    /// <inheritdoc />
    public void Dispose() => _gate.Dispose();

    private static ProfileOperationResult Success(string name) => new(name, null);

    private static ProfileOperationResult Fail(ProfileErrorCode error) => new(null, error);

    // Waits for the first reading, then takes the turn. File system problems become WriteFailed; nothing was changed then.
    private async Task<ProfileOperationResult> RunAsync(string operation, Func<Task<ProfileOperationResult>> body, CancellationToken ct)
    {
        await InitializeAsync(ct);
        await _gate.WaitAsync(ct);
        try
        {
            ProfileOperationResult result = await body();
            if (result.Error is { } error)
            {
                LogOperationFailed(operation, error);
            }

            return result;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            LogOperationCrashed(operation, exception);
            return Fail(ProfileErrorCode.WriteFailed);
        }
        finally
        {
            _gate.Release();
        }
    }

    private async Task InitializeCoreAsync()
    {
        Profile? profile = null;
        IReadOnlyList<string> names = [];
        try
        {
            await _settings.InitializeAsync();
            AppSettings settings = _settings.Current;
            await _profiles.EnsureDefaultAsync();
            names = (await _profiles.ListAsync()).Names;

            string? wanted = names.FirstOrDefault(name => string.Equals(name, settings.LastProfileName, StringComparison.OrdinalIgnoreCase))
                ?? names.FirstOrDefault(name => string.Equals(name, Strings.Profile_Default_Name, StringComparison.OrdinalIgnoreCase))
                ?? (names.Count > 0 ? names[0] : null);
            if (wanted is not null)
            {
                ProfileLoadResult loaded = await _profiles.LoadAsync(wanted);
                profile = loaded.Profile;
                NoteUpgrade(loaded);
            }
        }
        catch (Exception exception)
        {
            LogInitializationFailed(exception);
        }

        profile ??= DefaultProfile.Create(Strings.Profile_Default_Name);
        _current = profile;
        _names = names.Contains(profile.Name, StringComparer.OrdinalIgnoreCase) ? names : [profile.Name, .. names];
        RaiseNamesChanged();
        RaiseCurrentChanged(profile, ProfileChangeReason.Selected, ProfileChangeOrigin.Editor);
    }

    // A profile that was upgraded on load is announced once; the store has written it back, so the next load adds nothing.
    private void NoteUpgrade(ProfileLoadResult loaded)
    {
        if (loaded is { Profile: { } profile, AddedBuiltInKinds: > 0 })
        {
            SetPendingUpgrade(new ProfileUpgradeNotice(profile.Name, loaded.AddedBuiltInKinds));
        }
    }

    private void SetPendingUpgrade(ProfileUpgradeNotice? notice)
    {
        if (_pendingUpgrade == notice)
        {
            return;
        }

        _pendingUpgrade = notice;
        OnUiThread(() => PendingUpgradeChanged?.Invoke(this, EventArgs.Empty));
    }

    // Makes the profile current, remembers it for the next start, and tells the listeners.
    private async Task ActivateAsync(Profile profile, ProfileChangeReason reason, ProfileChangeOrigin origin)
    {
        _current = profile;
        await RememberAsync(profile.Name);
        RaiseCurrentChanged(profile, reason, origin);
    }

    // Not being able to remember the choice must not undo it: the settings service logs the failure and reports false.
    private async Task RememberAsync(string name) =>
        await _settings.UpdateAsync(settings => settings with { LastProfileName = name });

    private async Task RefreshNamesAsync(CancellationToken ct)
    {
        IReadOnlyList<string> names = (await _profiles.ListAsync(ct)).Names;
        if (!names.SequenceEqual(_names, StringComparer.Ordinal))
        {
            _names = names;
            RaiseNamesChanged();
        }
    }

    // "Name (bản sao)", then "Name (bản sao 2)", "Name (bản sao 3)"... the first that no profile uses.
    private string UniqueCopyName(string name)
    {
        string candidate = string.Format(CultureInfo.CurrentCulture, _duplicateNameFormat, name);
        for (int number = 2; _names.Contains(candidate, StringComparer.OrdinalIgnoreCase); number++)
        {
            candidate = string.Format(CultureInfo.CurrentCulture, _duplicateNumberedFormat, name, number);
        }

        return candidate;
    }

    private void RaiseCurrentChanged(Profile profile, ProfileChangeReason reason, ProfileChangeOrigin origin)
    {
        LogCurrentChanged(reason, origin);
        var args = new ProfileChangedEventArgs(profile, reason, origin);
        OnUiThread(() => CurrentChanged?.Invoke(this, args));
    }

    private void RaiseNamesChanged() => OnUiThread(() => NamesChanged?.Invoke(this, EventArgs.Empty));

    private void OnUiThread(Action action)
    {
        if (_uiContext is null || SynchronizationContext.Current == _uiContext)
        {
            action();
        }
        else
        {
            _uiContext.Post(_ => action(), null);
        }
    }

    // Log messages carry operation names and codes only, never rule names or values.
    [LoggerMessage(Level = LogLevel.Warning, Message = "Profile operation {Operation} failed ({Error})")]
    private partial void LogOperationFailed(string operation, ProfileErrorCode error);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Profile operation {Operation} failed with a file system error")]
    private partial void LogOperationCrashed(string operation, Exception exception);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Reading the settings or profiles failed; using the default profile")]
    private partial void LogInitializationFailed(Exception exception);

    [LoggerMessage(Level = LogLevel.Information, Message = "Profile in use changed ({Reason}, {Origin})")]
    private partial void LogCurrentChanged(ProfileChangeReason reason, ProfileChangeOrigin origin);
}
