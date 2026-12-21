using Veil.Core.Model;
using Veil.Core.Redaction;

namespace Veil.Core.Pipeline;

/// <summary>
/// The one place that decides what an approved finding is replaced with. The export (<see cref="ApplyService"/>) and the
/// preview of the review screen (<see cref="ReviewPreview"/>) both walk the files in order and the findings of each file in
/// the order of <see cref="FileScanResult.Findings"/>, and ask this planner for every approved one, so that the pseudonym
/// numbers of the preview are the numbers of the export. Not thread-safe because of the pseudonym map.
/// </summary>
internal sealed class ReplacementPlanner
{
    private readonly EditBuilder _editBuilder;
    private readonly PseudonymMap _map;
    private readonly IReadOnlyDictionary<ValueGroupKey, RedactionOptions>? _overrides;
    private readonly bool _forcePseudonyms;

    /// <summary>Creates a planner.</summary>
    /// <param name="profile">The profile whose rules choose the redaction methods.</param>
    /// <param name="map">The pseudonym state of the whole batch.</param>
    /// <param name="overrides">Redaction options chosen per value, or null.</param>
    /// <param name="forcePseudonyms">
    /// Replace every finding with a pseudonym, whatever method its rule or override says (restorable exports, plan 24).
    /// </param>
    public ReplacementPlanner(
        Profile profile,
        PseudonymMap map,
        IReadOnlyDictionary<ValueGroupKey, RedactionOptions>? overrides,
        bool forcePseudonyms = false)
    {
        _editBuilder = new EditBuilder(profile);
        _map = map;
        _overrides = overrides is { Count: > 0 } ? overrides : null;
        _forcePseudonyms = forcePseudonyms;
    }

    /// <summary>
    /// A file takes part in the numbering only when its scan finished and it has a source. This is the one rule both the
    /// export and the preview use to decide which files count.
    /// </summary>
    /// <param name="file">The scan result of the file.</param>
    /// <returns><see langword="true"/> when the approved findings of the file are replaced.</returns>
    public static bool IsExportable(FileScanResult file) => file.Status == FileScanState.Scanned && file.Source is not null;

    /// <summary>Builds the edit of an approved finding, with the override of its value when there is one.</summary>
    /// <param name="finding">The approved finding.</param>
    /// <returns>The edit at the place of the finding.</returns>
    public TextEdit Build(Finding finding) =>
        _forcePseudonyms
            ? _editBuilder.BuildPseudonym(finding, _map, FindOverride(finding))
            : _editBuilder.Build(finding, _map, FindOverride(finding));

    /// <summary>Gets the override that applies to a finding.</summary>
    /// <param name="finding">The finding.</param>
    /// <returns>The options chosen for the value of the finding, or null.</returns>
    public RedactionOptions? FindOverride(Finding finding) =>
        _overrides is not null && _overrides.TryGetValue(ValueGroupKey.For(finding), out RedactionOptions? options) ? options : null;
}
