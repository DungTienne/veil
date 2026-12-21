using Veil.Core.Model;
using Veil.Core.Redaction;

namespace Veil.Core.Pipeline;

/// <summary>
/// Shows what each value of the review screen would be replaced with, before anything is exported.
/// </summary>
/// <remarks>
/// The files and findings are walked exactly as <see cref="ApplyService"/> does it in its planning step (file order, then
/// the order of <see cref="FileScanResult.Findings"/>, approved findings only, through the same
/// <see cref="ReplacementPlanner"/>), so the numbers of pseudonyms equal the ones of the export, and they are numbered
/// again when an earlier value is left out. Fake values are only examples: they are drawn at random and change from one
/// export to the next. The work is one pass over the approved findings; a value whose group was seen already is skipped
/// without building its edit, because it can only get the replacement its group got the first time.
/// </remarks>
public static class ReviewPreview
{
    /// <summary>Computes the replacement of the first approved occurrence of every value group.</summary>
    /// <param name="profile">The profile whose rules choose the redaction methods; the one of the scan.</param>
    /// <param name="items">The files in export order with their approved findings, as they would be exported.</param>
    /// <param name="overrides">Redaction options chosen per value, or null.</param>
    /// <param name="random">Source of randomness for fake values; tests pass a seeded instance.</param>
    /// <param name="forcePseudonyms">
    /// Show the pseudonym of every value whatever its method is, as an export with <see cref="ExportOptions.EnableRecovery"/> does.
    /// </param>
    /// <returns>
    /// The replacement text of each group that has at least one approved finding. Groups without an approved finding are absent.
    /// </returns>
    /// <exception cref="ArgumentException">An approved finding is not a finding of the scan result of its file.</exception>
    /// <exception cref="InvalidOperationException">A finding belongs to a rule that is not in the profile.</exception>
    public static IReadOnlyDictionary<ValueGroupKey, string> Compute(
        Profile profile,
        IReadOnlyList<FileExportItem> items,
        IReadOnlyDictionary<ValueGroupKey, RedactionOptions>? overrides = null,
        Random? random = null,
        bool forcePseudonyms = false)
    {
        ArgumentNullException.ThrowIfNull(profile);
        ArgumentNullException.ThrowIfNull(items);

        var planner = new ReplacementPlanner(profile, new PseudonymMap(random), overrides, forcePseudonyms);
        var preview = new Dictionary<ValueGroupKey, string>();
        for (int index = 0; index < items.Count; index++)
        {
            FileExportItem item = items[index];
            ArgumentNullException.ThrowIfNull(item);
            ArgumentNullException.ThrowIfNull(item.File);
            ArgumentNullException.ThrowIfNull(item.Approved);
            if (!ReplacementPlanner.IsExportable(item.File) || item.Approved.Count == 0)
            {
                continue;
            }

            HashSet<FindingKey> approved = FindingKey.SetOf(item.Approved);
            int matched = 0;
            foreach (Finding finding in item.File.Findings)
            {
                if (!approved.Contains(FindingKey.Of(finding)))
                {
                    continue;
                }

                matched++;
                ValueGroupKey group = ValueGroupKey.For(finding);
                if (!preview.ContainsKey(group))
                {
                    preview[group] = planner.Build(finding).Replacement;
                }
            }

            if (matched != approved.Count)
            {
                throw new ArgumentException(
                    $"An approved finding of item {index} is not a finding of the scan result of '{Path.GetFileName(item.File.Path)}'.",
                    nameof(items));
            }
        }

        return preview;
    }
}
