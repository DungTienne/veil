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
    string? LastProfileName = null)
{
    /// <summary>The schema version written by this build.</summary>
    public const int CurrentSchemaVersion = 1;

    /// <summary>The file name suffix used when none (or an unusable one) is configured.</summary>
    public const string DefaultFileNameSuffix = "_cleaned";

    /// <summary>The name of the subfolder used by <see cref="OutputFolderMode.SubfolderBesideSource"/>.</summary>
    public const string OutputSubfolderName = "Veil_cleaned";

    private const int MinParallelFiles = 1;
    private const int MaxParallelFilesLimit = 16;
    private const int MaxAutoParallelFiles = 4;

    /// <summary>The settings a new user starts with.</summary>
    public static AppSettings Default { get; } = new();

    /// <summary>Which hidden information is removed from an exported file.</summary>
    public MetadataOptions Metadata { get; init; } = Metadata ?? MetadataOptions.Default;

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
