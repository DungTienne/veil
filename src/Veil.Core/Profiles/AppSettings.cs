using Veil.Core.Metadata;

namespace Veil.Core.Profiles;

/// <summary>
/// The user's application settings. Persisted as JSON by <see cref="SettingsStore"/>; never contains file content
/// or detected values.
/// </summary>
/// <param name="SchemaVersion">Version of the JSON schema these settings were written with.</param>
/// <param name="Theme">The color theme.</param>
/// <param name="MaxParallelFiles">How many files are processed at the same time; <c>null</c> means choose automatically.</param>
/// <param name="OutputFolder">Where exported files are written.</param>
/// <param name="CustomOutputFolder">The folder used when <paramref name="OutputFolder"/> is <see cref="OutputFolderMode.Custom"/>.</param>
/// <param name="FileNameSuffix">The text appended to the file name (before the extension) of an exported file.</param>
/// <param name="VerifyAfterExport">Whether an exported file is scanned again to confirm that nothing sensitive is left.</param>
/// <param name="Metadata">Which hidden information is removed from an exported file; <c>null</c> means <see cref="MetadataOptions.Default"/>.</param>
/// <param name="HideValuesInReview">Whether detected values are hidden on the review screen.</param>
/// <param name="LastProfileName">The name of the profile that was selected last, if any.</param>
/// <param name="RecentFiles">The source files cleaned most recently, newest first; <c>null</c> means none.</param>
/// <param name="ExportRecoveryEnabled">Whether the export screen starts with "allow restore" on: the export then uses pseudonyms for every rule and saves a recovery key (plan 24, ADR-019).</param>
public sealed record AppSettings(
    int SchemaVersion = AppSettings.CurrentSchemaVersion,
    ThemePreference Theme = ThemePreference.System,
    int? MaxParallelFiles = null,
    OutputFolderMode OutputFolder = OutputFolderMode.SubfolderBesideSource,
    string? CustomOutputFolder = null,
    string FileNameSuffix = AppSettings.DefaultFileNameSuffix,
    bool VerifyAfterExport = true,
    MetadataOptions? Metadata = null,
    bool HideValuesInReview = false,
    string? LastProfileName = null,
    IReadOnlyList<RecentFile>? RecentFiles = null,
    bool ExportRecoveryEnabled = false,
    bool PasteRestoreEnabled = true)
{
    /// <summary>The schema version written by this build.</summary>
    public const int CurrentSchemaVersion = 1;

    /// <summary>The file name suffix used when none (or an unusable one) is configured.</summary>
    public const string DefaultFileNameSuffix = "_cleaned";

    /// <summary>The name of the subfolder used by <see cref="OutputFolderMode.SubfolderBesideSource"/>.</summary>
    public const string OutputSubfolderName = "Veil_cleaned";

    /// <summary>The most entries <see cref="RecentFiles"/> keeps.</summary>
    public const int MaxRecentFiles = 10;

    private const int MinParallelFiles = 1;
    private const int MaxParallelFilesLimit = 16;
    private const int MaxAutoParallelFiles = 4;

    /// <summary>The settings a new user starts with.</summary>
    public static AppSettings Default { get; } = new();

    /// <summary>Which hidden information is removed from an exported file.</summary>
    public MetadataOptions Metadata { get; init; } = Metadata ?? MetadataOptions.Default;

    /// <summary>
    /// The source files cleaned most recently, newest first (at most <see cref="MaxRecentFiles"/>). An empty list is
    /// always the same instance so that settings without recent files compare equal; for a non-empty list the
    /// record equality compares the list by reference.
    /// </summary>
    public IReadOnlyList<RecentFile> RecentFiles { get; init; } = RecentFiles is { Count: > 0 } ? RecentFiles : [];

    /// <summary>Puts files at the top of <see cref="RecentFiles"/>.</summary>
    /// <param name="paths">Full paths of the cleaned source files; the first one ends up on top. Null or blank paths are skipped.</param>
    /// <param name="at">When the files were cleaned.</param>
    /// <returns>
    /// New settings in which the given files come first, an older entry with the same path (ignoring case) is dropped,
    /// repeated paths in <paramref name="paths"/> count once, and at most <see cref="MaxRecentFiles"/> entries are kept.
    /// </returns>
    public AppSettings WithRecentFiles(IEnumerable<string> paths, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(paths);

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var result = new List<RecentFile>();
        foreach (var path in paths)
        {
            if (!string.IsNullOrWhiteSpace(path) && seen.Add(path))
            {
                result.Add(new RecentFile(path, at));
            }
        }

        result.AddRange(RecentFiles.Where(existing => seen.Add(existing.Path)));

        return this with { RecentFiles = result.Count == 0 ? [] : result.Take(MaxRecentFiles).ToList() };
    }

    /// <summary>Removes every entry from <see cref="RecentFiles"/>.</summary>
    /// <returns>New settings without recent files.</returns>
    public AppSettings ClearRecentFiles() => this with { RecentFiles = [] };

    /// <summary>The number of files to process at the same time.</summary>
    /// <param name="cpuCount">The number of logical processors, typically <see cref="Environment.ProcessorCount"/>.</param>
    /// <returns>
    /// <see cref="MaxParallelFiles"/> limited to 1-16 when set; otherwise one less than <paramref name="cpuCount"/>,
    /// limited to 1-4 (one core stays free for the UI).
    /// </returns>
    public int EffectiveParallelFiles(int cpuCount) =>
        MaxParallelFiles is { } configured
            ? Math.Clamp(configured, MinParallelFiles, MaxParallelFilesLimit)
            : Math.Clamp(cpuCount - 1, MinParallelFiles, MaxAutoParallelFiles);

    /// <summary>The file name suffix that is safe to use.</summary>
    /// <returns>
    /// <see cref="FileNameSuffix"/>, or <see cref="DefaultFileNameSuffix"/> when it is empty, blank or contains
    /// characters that are not allowed in a file name.
    /// </returns>
    public string GetNormalizedFileNameSuffix() =>
        string.IsNullOrWhiteSpace(FileNameSuffix) || FileNameSuffix.AsSpan().IndexOfAny(Path.GetInvalidFileNameChars()) >= 0
            ? DefaultFileNameSuffix
            : FileNameSuffix;
}
