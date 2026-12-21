using Veil.Core.Metadata;
using Veil.Core.Profiles;

namespace Veil.Core.Pipeline;

/// <summary>How an export names, writes, cleans and checks the new files.</summary>
/// <param name="OutputFolder">Where the new files go.</param>
/// <param name="CustomOutputFolder">The folder used for <see cref="OutputFolderMode.Custom"/>; when empty the subfolder mode is used.</param>
/// <param name="FileNameSuffix">Text added to the file name before the extension (<c>_cleaned</c> gives <c>report_cleaned.xlsx</c>).</param>
/// <param name="Metadata">Which hidden information is removed from every new file (F10).</param>
/// <param name="Verify">Whether every new file is scanned again with the same profile before it is kept (F20).</param>
/// <param name="MaxParallelFiles">How many files are written at once (at least 1).</param>
public sealed record ExportOptions(
    OutputFolderMode OutputFolder,
    string? CustomOutputFolder,
    string FileNameSuffix,
    MetadataOptions Metadata,
    bool Verify,
    int MaxParallelFiles)
{
    /// <summary>
    /// How many sheets of the new workbooks are checked at once across the whole export, shared by all files (at least 1).
    /// Defaults to <see cref="BatchOptions.DefaultMaxParallelSheets"/>, the same rule as for scanning.
    /// </summary>
    public int MaxParallelSheets { get; init; } = BatchOptions.DefaultMaxParallelSheets;

    /// <summary>
    /// Makes the export restorable (plan 24, ADR-019): every approved finding is replaced with a numbered pseudonym, whatever
    /// method its rule or override says, and <see cref="ExportResult.RecoveryKey"/> carries the table that turns the pseudonyms
    /// back into the original values. The export itself writes nothing about it to disk. Off by default.
    /// </summary>
    public bool EnableRecovery { get; init; }

    /// <summary>Takes the export options from the settings of the user.</summary>
    /// <param name="settings">The settings.</param>
    /// <param name="cpuCount">The number of logical processors, typically <see cref="Environment.ProcessorCount"/>.</param>
    /// <returns>Options with the usable file name suffix and the effective number of parallel files.</returns>
    public static ExportOptions FromSettings(AppSettings settings, int cpuCount)
    {
        ArgumentNullException.ThrowIfNull(settings);

        return new ExportOptions(
            settings.OutputFolder,
            settings.CustomOutputFolder,
            settings.GetNormalizedFileNameSuffix(),
            settings.Metadata,
            settings.VerifyAfterExport,
            settings.EffectiveParallelFiles(cpuCount));
    }
}
