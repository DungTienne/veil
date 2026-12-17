using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Veil.Core.Model;

namespace Veil.Core.Profiles;

/// <summary>
/// Keeps profiles as one JSON file each in a folder. Profiles are identified by the <see cref="Profile.Name"/> stored
/// inside the file (unique without regard to case), never by the file name, which is only a sanitized copy of it.
/// Expected failures are returned as <see cref="ProfileErrorCode"/>; the store never logs profile content.
/// </summary>
public sealed partial class ProfileStore : IDisposable
{
    private const string FileExtension = ".json";
    private const string FallbackFileStem = "profile";
    private const int MaxFileStemLength = 100;

    private static readonly HashSet<string> _reservedDeviceNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "CON", "PRN", "AUX", "NUL",
        "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
        "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9",
    };

    private readonly string _folder;
    private readonly string _defaultProfileName;
    private readonly ILogger<ProfileStore> _logger;

    // Operations read the whole folder and then write; one at a time keeps the check and the write consistent.
    private readonly SemaphoreSlim _gate = new(1, 1);

    /// <summary>Creates a store for the profiles folder.</summary>
    /// <param name="folder">The folder holding the profile files (created when first written to).</param>
    /// <param name="defaultProfileName">Name of the default profile (a UI string supplied by the caller).</param>
    /// <param name="logger">Optional logger; only file names and error codes are logged.</param>
    public ProfileStore(string folder, string defaultProfileName, ILogger<ProfileStore>? logger = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(folder);
        ArgumentException.ThrowIfNullOrWhiteSpace(defaultProfileName);

        _folder = folder;
        _defaultProfileName = defaultProfileName.Trim();
        _logger = logger ?? NullLogger<ProfileStore>.Instance;
    }

    /// <summary>Releases the lock that serializes operations.</summary>
    public void Dispose() => _gate.Dispose();

    /// <summary>Lists the usable profiles and the files that could not be read. Never throws for a broken file.</summary>
    /// <param name="cancellationToken">Cancels the listing.</param>
    public async Task<ProfileListResult> ListAsync(CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var entries = await ReadEntriesAsync(cancellationToken).ConfigureAwait(false);
            var names = entries
                .Where(entry => entry.Profile is not null)
                .Select(entry => entry.Profile!.Name)
                .Order(StringComparer.OrdinalIgnoreCase)
                .ToList();
            var broken = entries
                .Where(entry => entry.Error is not null)
                .Select(entry => new BrokenProfileFile(Path.GetFileName(entry.Path), entry.Error!.Value))
                .ToList();
            return new ProfileListResult(names, broken);
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>Loads a profile by name.</summary>
    /// <param name="name">The profile name (case-insensitive).</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>
    /// The profile, or <see cref="ProfileErrorCode.NotFound"/>. When no usable profile has that name but a damaged
    /// file with the matching file name exists, its error (<see cref="ProfileErrorCode.Corrupted"/> or
    /// <see cref="ProfileErrorCode.NewerVersion"/>) is returned instead. A profile that lacks built-in rules of kinds added
    /// by a newer version of the app gets them (see <see cref="BuiltInRuleUpgrade"/>) and is written back once, so
    /// <see cref="ProfileLoadResult.AddedBuiltInKinds"/> is non-zero on the first load only. Failing to write it back does not
    /// fail the load.
    /// </returns>
    public async Task<ProfileLoadResult> LoadAsync(string name, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(name);

        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var entries = await ReadEntriesAsync(cancellationToken).ConfigureAwait(false);
            var entry = FindEntry(entries, name);
            if (entry is null)
            {
                return Find(entries, name);
            }

            var (upgraded, added) = BuiltInRuleUpgrade.AddMissing(entry.Profile!);
            if (added > 0)
            {
                await TrySaveUpgradedAsync(entry.Path, upgraded, cancellationToken).ConfigureAwait(false);
            }

            return ProfileLoadResult.Success(upgraded, added);
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>Creates, overwrites or renames a profile (atomic write; the old file is removed on rename).</summary>
    /// <param name="profile">The profile to save; it is written with the current schema version and a trimmed name.</param>
    /// <param name="previousName">
    /// The name the profile had when it was loaded, or <c>null</c> for a new profile. A new profile whose name is
    /// already used gives <see cref="ProfileErrorCode.NameTaken"/>; an existing one (same <paramref name="previousName"/>
    /// or a rename) replaces the old file.
    /// </param>
    /// <param name="cancellationToken">Cancels the write.</param>
    public async Task<ProfileOperationResult> SaveAsync(Profile profile, string? previousName, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(profile);

        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var entries = await ReadEntriesAsync(cancellationToken).ConfigureAwait(false);
            return await SaveCoreAsync(profile, previousName, entries, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>
    /// Deletes a profile. When no usable profile remains, the default profile is created again so the app always has one.
    /// </summary>
    /// <param name="name">The profile name (case-insensitive).</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    public async Task<ProfileOperationResult> DeleteAsync(string name, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(name);

        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var entries = await ReadEntriesAsync(cancellationToken).ConfigureAwait(false);
            var entry = FindEntry(entries, name);
            if (entry is null)
            {
                return ProfileOperationResult.Failure(ProfileErrorCode.NotFound);
            }

            File.Delete(entry.Path);
            var deletedFileName = Path.GetFileName(entry.Path);
            LogDeleted(deletedFileName);

            var remaining = await ReadEntriesAsync(cancellationToken).ConfigureAwait(false);
            if (!remaining.Any(candidate => candidate.Profile is not null))
            {
                await WriteDefaultAsync(remaining, replaceCorruptedFile: false, cancellationToken).ConfigureAwait(false);
            }

            return ProfileOperationResult.Success(entry.Profile!.Name);
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>
    /// Imports a profile from a file. The source file is only read. A name that is already used gets a suffix:
    /// "Name (2)", "Name (3)"...
    /// </summary>
    /// <param name="path">The profile JSON file to import.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <returns>The name the profile was saved under, or <see cref="ProfileErrorCode.Corrupted"/>,
    /// <see cref="ProfileErrorCode.NewerVersion"/> or <see cref="ProfileErrorCode.NotFound"/> (the file does not exist).</returns>
    public async Task<ProfileOperationResult> ImportAsync(string path, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);

        byte[] content;
        try
        {
            content = await File.ReadAllBytesAsync(path, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is FileNotFoundException or DirectoryNotFoundException)
        {
            return ProfileOperationResult.Failure(ProfileErrorCode.NotFound);
        }

        var readError = TryParseProfile(content, out var imported);
        if (readError is not null)
        {
            var rejectedFileName = Path.GetFileName(path);
            LogImportRejected(rejectedFileName, readError.Value);
            return ProfileOperationResult.Failure(readError.Value);
        }

        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var entries = await ReadEntriesAsync(cancellationToken).ConfigureAwait(false);
            var (upgradedImport, added) = BuiltInRuleUpgrade.AddMissing(imported!);
            imported = upgradedImport;
            var name = imported.Name.Trim();
            var uniqueName = name;
            for (var number = 2; FindEntry(entries, uniqueName) is not null; number++)
            {
                uniqueName = $"{name} ({number})";
            }

            var saved = await SaveCoreAsync(imported with { Name = uniqueName }, previousName: null, entries, cancellationToken).ConfigureAwait(false);
            return saved.IsSuccess ? saved with { AddedBuiltInKinds = added } : saved;
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>Writes a profile as JSON to <paramref name="destinationPath"/> (atomic; an existing file is replaced).</summary>
    /// <param name="name">The profile name (case-insensitive).</param>
    /// <param name="destinationPath">Where to write the file.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    public async Task<ProfileOperationResult> ExportAsync(string name, string destinationPath, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(name);
        ArgumentException.ThrowIfNullOrWhiteSpace(destinationPath);

        ProfileLoadResult loaded;
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            loaded = Find(await ReadEntriesAsync(cancellationToken).ConfigureAwait(false), name);
        }
        finally
        {
            _gate.Release();
        }

        if (loaded.Profile is null)
        {
            return ProfileOperationResult.Failure(loaded.Error!.Value);
        }

        var content = ProfileJson.Serialize(loaded.Profile, ProfileJson.ProfileTypeInfo);
        await AtomicFile.WriteAllBytesAsync(destinationPath, content, cancellationToken).ConfigureAwait(false);
        return ProfileOperationResult.Success(loaded.Profile.Name);
    }

    /// <summary>
    /// Overwrites the default profile (or creates it) with <see cref="DefaultProfile.Create"/>. A corrupted file with the
    /// default profile's file name is replaced too; a file from a newer version is never touched.
    /// </summary>
    /// <param name="cancellationToken">Cancels the operation.</param>
    public async Task<ProfileOperationResult> RestoreDefaultAsync(CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var entries = await ReadEntriesAsync(cancellationToken).ConfigureAwait(false);
            await WriteDefaultAsync(entries, replaceCorruptedFile: true, cancellationToken).ConfigureAwait(false);
            return ProfileOperationResult.Success(_defaultProfileName);
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>Creates the default profile when the folder has no usable profile.</summary>
    /// <param name="cancellationToken">Cancels the operation.</param>
    public async Task EnsureDefaultAsync(CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var entries = await ReadEntriesAsync(cancellationToken).ConfigureAwait(false);
            if (!entries.Any(entry => entry.Profile is not null))
            {
                await WriteDefaultAsync(entries, replaceCorruptedFile: false, cancellationToken).ConfigureAwait(false);
            }
        }
        finally
        {
            _gate.Release();
        }
    }

    private static string ToFileStem(string name)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var stem = string.Create(name.Length, name, (span, source) =>
        {
            for (var index = 0; index < source.Length; index++)
            {
                span[index] = invalid.Contains(source[index]) ? '_' : source[index];
            }
        });

        if (stem.Length > MaxFileStemLength)
        {
            stem = stem[..MaxFileStemLength];
        }

        // Windows drops trailing dots and spaces, which would make the name differ from the file that gets created.
        stem = stem.Trim().TrimEnd('.', ' ');
        if (stem.Length == 0)
        {
            return FallbackFileStem;
        }

        var firstDot = stem.IndexOf('.', StringComparison.Ordinal);
        var baseName = firstDot < 0 ? stem : stem[..firstDot];
        return _reservedDeviceNames.Contains(baseName.TrimEnd()) ? "_" + stem : stem;
    }

    private static ProfileErrorCode? TryParseProfile(byte[] content, out Profile? profile)
    {
        var status = ProfileJson.TryRead(content, ProfileJson.ProfileTypeInfo, Profile.CurrentSchemaVersion, out profile);
        if (status == JsonReadStatus.NewerVersion)
        {
            return ProfileErrorCode.NewerVersion;
        }

        // System.Text.Json does not enforce non-nullable members, so check what the rest of the app relies on.
        if (status != JsonReadStatus.Ok
            || string.IsNullOrWhiteSpace(profile!.Name)
            || profile.Rules is null
            || profile.Allowlist is null)
        {
            profile = null;
            return ProfileErrorCode.Corrupted;
        }

        return null;
    }

    private static Entry? FindEntry(List<Entry> entries, string name)
    {
        var trimmed = name.Trim();
        return entries.Find(entry => entry.Profile is not null
            && string.Equals(entry.Profile.Name.Trim(), trimmed, StringComparison.OrdinalIgnoreCase));
    }

    private static ProfileLoadResult Find(List<Entry> entries, string name)
    {
        var entry = FindEntry(entries, name);
        if (entry is not null)
        {
            return ProfileLoadResult.Success(entry.Profile!);
        }

        // The user may have picked the name of a damaged file: its file name is the sanitized profile name.
        var stem = ToFileStem(name.Trim());
        var broken = entries.Find(candidate => candidate.Error is not null
            && string.Equals(Path.GetFileNameWithoutExtension(candidate.Path), stem, StringComparison.OrdinalIgnoreCase));
        return ProfileLoadResult.Failure(broken?.Error ?? ProfileErrorCode.NotFound);
    }

    private async Task<List<Entry>> ReadEntriesAsync(CancellationToken cancellationToken)
    {
        var entries = new List<Entry>();
        if (!Directory.Exists(_folder))
        {
            return entries;
        }

        var seenNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var paths = Directory.EnumerateFiles(_folder, "*" + FileExtension)
            .Where(path => string.Equals(Path.GetExtension(path), FileExtension, StringComparison.OrdinalIgnoreCase))
            .Order(StringComparer.OrdinalIgnoreCase);

        foreach (var path in paths)
        {
            var content = await File.ReadAllBytesAsync(path, cancellationToken).ConfigureAwait(false);
            var error = TryParseProfile(content, out var profile);
            var fileName = Path.GetFileName(path);
            if (error is not null)
            {
                LogFileUnusable(fileName, error.Value);
                entries.Add(new Entry(path, null, error));
            }
            else if (seenNames.Add(profile!.Name.Trim()))
            {
                entries.Add(new Entry(path, profile, null));
            }
            else
            {
                // Two files claim the same name (for example a copied file); the first one wins.
                LogDuplicateName(fileName);
            }
        }

        return entries;
    }

    private async Task<ProfileOperationResult> SaveCoreAsync(
        Profile profile,
        string? previousName,
        List<Entry> entries,
        CancellationToken cancellationToken)
    {
        var name = profile.Name?.Trim();
        if (string.IsNullOrEmpty(name))
        {
            return ProfileOperationResult.Failure(ProfileErrorCode.InvalidName);
        }

        var previous = previousName is null ? null : FindEntry(entries, previousName);
        var existing = FindEntry(entries, name);
        if (existing is not null && !ReferenceEquals(existing, previous))
        {
            return ProfileOperationResult.Failure(ProfileErrorCode.NameTaken);
        }

        // Updating in place keeps the file name; a new name gets a fresh, non-colliding file.
        var path = existing?.Path ?? ResolveNewPath(name, previous?.Path, overwritablePaths: []);
        await WriteProfileAsync(path, profile with { Name = name }, cancellationToken).ConfigureAwait(false);

        if (previous is not null && !string.Equals(previous.Path, path, StringComparison.OrdinalIgnoreCase))
        {
            File.Delete(previous.Path);
        }

        return ProfileOperationResult.Success(name);
    }

    // The upgrade is also applied in memory, so a profile in a read-only folder still works; it is simply upgraded again next time.
    private async Task TrySaveUpgradedAsync(string path, Profile upgraded, CancellationToken cancellationToken)
    {
        try
        {
            await WriteProfileAsync(path, upgraded, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            var fileName = Path.GetFileName(path);
            LogUpgradeNotSaved(fileName);
        }
    }

    private async Task WriteDefaultAsync(List<Entry> entries, bool replaceCorruptedFile, CancellationToken cancellationToken)
    {
        var existing = FindEntry(entries, _defaultProfileName);

        // Only a corrupted file may be replaced, and only when the user asked to restore: a file from a newer version
        // holds work that this build cannot read but must not destroy.
        var replaceablePaths = replaceCorruptedFile
            ? entries.Where(entry => entry.Error == ProfileErrorCode.Corrupted).Select(entry => entry.Path).ToList()
            : [];
        var path = existing?.Path ?? ResolveNewPath(_defaultProfileName, reusablePath: null, replaceablePaths);
        await WriteProfileAsync(path, DefaultProfile.Create(_defaultProfileName), cancellationToken).ConfigureAwait(false);
    }

    private async Task WriteProfileAsync(string path, Profile profile, CancellationToken cancellationToken)
    {
        var content = ProfileJson.Serialize(profile with { SchemaVersion = Profile.CurrentSchemaVersion }, ProfileJson.ProfileTypeInfo);
        await AtomicFile.WriteAllBytesAsync(path, content, cancellationToken).ConfigureAwait(false);
        var fileName = Path.GetFileName(path);
        LogSaved(fileName);
    }

    // Two names can sanitize to the same file name, so a taken file name gets " (2)", " (3)"...
    private string ResolveNewPath(string name, string? reusablePath, IReadOnlyCollection<string> overwritablePaths)
    {
        var stem = ToFileStem(name);
        for (var number = 1; ; number++)
        {
            var fileName = number == 1 ? stem + FileExtension : $"{stem} ({number}){FileExtension}";
            var candidate = Path.Combine(_folder, fileName);
            if (!File.Exists(candidate)
                || IsSamePath(candidate, reusablePath)
                || overwritablePaths.Any(path => IsSamePath(candidate, path)))
            {
                return candidate;
            }
        }
    }

    private static bool IsSamePath(string left, string? right) =>
        right is not null && string.Equals(left, right, StringComparison.OrdinalIgnoreCase);

    // Log messages carry file names and error codes only, never profile content.
    [LoggerMessage(Level = LogLevel.Warning, Message = "Profile file {FileName} cannot be used ({Error})")]
    private partial void LogFileUnusable(string fileName, ProfileErrorCode error);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Profile file {FileName} repeats the name of another profile and is ignored")]
    private partial void LogDuplicateName(string fileName);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Import of {FileName} rejected ({Error})")]
    private partial void LogImportRejected(string fileName, ProfileErrorCode error);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Profile file {FileName} was upgraded in memory but could not be written back")]
    private partial void LogUpgradeNotSaved(string fileName);

    [LoggerMessage(Level = LogLevel.Information, Message = "Saved profile file {FileName}")]
    private partial void LogSaved(string fileName);

    [LoggerMessage(Level = LogLevel.Information, Message = "Deleted profile file {FileName}")]
    private partial void LogDeleted(string fileName);

    private sealed record Entry(string Path, Profile? Profile, ProfileErrorCode? Error);
}
