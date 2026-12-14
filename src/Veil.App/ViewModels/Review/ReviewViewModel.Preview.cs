using Veil.App.Resources;
using Veil.Core.Detection;
using Veil.Core.Model;
using Veil.Core.Pipeline;

namespace Veil.App.ViewModels.Review;

// The counts of the footer and of the file list, the preview of the result, and the request that the export takes.
public sealed partial class ReviewViewModel
{
    private CancellationTokenSource? _previewCancellation;
    private Task _latestPreview = Task.CompletedTask;
    private Task _latestRebuild = Task.CompletedTask;

    // Only the latest preview may show its result: a number that grows with every change tells which one that is.
    private int _previewVersion;

    /// <summary>
    /// Builds what the export (#17) needs: the scan (with the profile as it is now, allowlist included, and the warnings about
    /// rules that were skipped or ran out of time), every file with the places that will be replaced, in export order, and the
    /// method chosen for single values. A place is replaced when its value is not on the allowlist and the user left it selected.
    /// </summary>
    /// <param name="options">How the new files are named, written, cleaned and checked.</param>
    /// <param name="invalidRules">The enabled rules that were skipped in the scan; the report lists them as warnings.</param>
    /// <param name="timedOutRuleIds">The ids of the rules that ran out of time in the scan; the report lists them as warnings.</param>
    /// <returns>The request for <c>ApplyService.ExportAsync</c>.</returns>
    public ExportRequest BuildExportRequest(ExportOptions options, IReadOnlyList<InvalidRule> invalidRules, IReadOnlyList<string> timedOutRuleIds)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(invalidRules);
        ArgumentNullException.ThrowIfNull(timedOutRuleIds);

        var job = new ScanJob(_profile, _session.Files, [.. invalidRules], [.. timedOutRuleIds], TimeSpan.Zero);
        Dictionary<ValueGroupKey, RedactionOptions> overrides = SnapshotOverrides();
        return new ExportRequest(job, BuildApprovedItems(), options, overrides.Count > 0 ? overrides : null);
    }

    // The files in order with the findings that will be replaced. The order inside a file does not matter to the export.
    private List<FileExportItem> BuildApprovedItems()
    {
        IReadOnlyList<FileScanResult> files = _session.Files;
        var approved = new List<Finding>?[files.Count];
        foreach (ValueGroupViewModel group in _allGroups)
        {
            if (group.SelectedCount == 0)
            {
                continue;
            }

            foreach (OccurrenceRef occurrence in group.Data.Occurrences)
            {
                if (group.IsOccurrenceSelected(occurrence.Finding))
                {
                    (approved[occurrence.FileIndex] ??= []).Add(occurrence.Finding);
                }
            }
        }

        var items = new List<FileExportItem>(files.Count);
        for (int i = 0; i < files.Count; i++)
        {
            items.Add(new FileExportItem(files[i], approved[i] ?? []));
        }

        return items;
    }

    private Dictionary<ValueGroupKey, RedactionOptions> SnapshotOverrides()
    {
        var overrides = new Dictionary<ValueGroupKey, RedactionOptions>();
        foreach (ValueGroupViewModel group in _allGroups)
        {
            if (group.Override is { } options)
            {
                overrides[group.Key] = options;
            }
        }

        return overrides;
    }

    // Recounts what the footer, the file list and the header checkbox show. One pass over the values.
    private void RefreshStats()
    {
        int fileCount = _session.Files.Count;
        var fileValues = new int[fileCount];
        var fileProcess = new int[fileCount];
        int process = 0;
        int skip = 0;
        int medium = 0;
        foreach (ValueGroupViewModel group in _allGroups)
        {
            bool processed = group.SelectedCount > 0;
            if (processed)
            {
                process++;
                if (!group.IsHighConfidence)
                {
                    medium++;
                }
            }
            else
            {
                skip++;
            }

            foreach (int fileIndex in group.Data.FileIndexes)
            {
                fileValues[fileIndex]++;
                if (processed && group.HasSelectedPlaceIn(fileIndex))
                {
                    fileProcess[fileIndex]++;
                }
            }
        }

        ProcessCount = process;
        SkipCount = skip;
        MediumCount = medium;

        int totalSheets = 0;
        for (int i = 0; i < fileCount; i++)
        {
            totalSheets += _session.Files[i].Sheets.Count;
        }

        _allFilesItem.SetCounts(_allGroups.Length, process, totalSheets);
        foreach (ReviewFileItemViewModel item in Files)
        {
            if (!item.IsAll)
            {
                item.SetCounts(fileValues[item.FileIndex], fileProcess[item.FileIndex]);
            }
        }

        UpdateAllFilteredChecked();
    }

    // Checked when every row of the table that can be changed is replaced, unchecked when none is, null when some are.
    private void UpdateAllFilteredChecked()
    {
        int rows = 0;
        int replaced = 0;
        foreach (ValueGroupViewModel group in FilteredGroups)
        {
            if (group.IsAllowlisted)
            {
                continue;
            }

            rows++;
            if (group.IsProcess)
            {
                replaced++;
            }
            else if (group.IsPartial)
            {
                // A partly replaced row makes the state mixed, whatever the other rows are.
                AllFilteredChecked = null;
                return;
            }
        }

        AllFilteredChecked = rows > 0 && replaced == rows ? true : replaced == 0 ? false : null;
    }

    // Computes the preview 0.3 s after the last change (at once when asked), off the UI thread, and drops stale results.
    private void SchedulePreview(bool immediate)
    {
        _previewCancellation?.Cancel();
        var cancellation = CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token);
        _previewCancellation = cancellation;
        int version = ++_previewVersion;
        _latestPreview = RunPreviewAsync(version, immediate ? TimeSpan.Zero : _debounce, cancellation.Token);
    }

    private async Task RunPreviewAsync(int version, TimeSpan delay, CancellationToken cancellationToken)
    {
        try
        {
            if (delay > TimeSpan.Zero)
            {
                await Task.Delay(delay, _timeProvider, cancellationToken);
            }

            // What is decided now is what the preview shows; it is read on the UI thread, the work happens elsewhere.
            Profile profile = _profile;
            List<FileExportItem> items = BuildApprovedItems();
            Dictionary<ValueGroupKey, RedactionOptions> overrides = SnapshotOverrides();
            IReadOnlyDictionary<ValueGroupKey, string> preview = await Task.Run(
                () => _computePreview(profile, items, overrides.Count > 0 ? overrides : null),
                cancellationToken);

            if (version != _previewVersion || cancellationToken.IsCancellationRequested)
            {
                return;
            }

            foreach (ValueGroupViewModel group in _allGroups)
            {
                group.SetPreview(preview.TryGetValue(group.Key, out string? text) ? DisplayText(text) : null);
            }
        }
        catch (OperationCanceledException)
        {
            // Replaced by a newer preview, or the review was disposed.
        }
        catch (Exception exception)
        {
            LogPreviewFailed(exception);
        }
    }

    // A value that is removed has no text to show.
    private static string DisplayText(string replacement) => replacement.Length == 0 ? Strings.Review_Preview_Removed_Text : replacement;
}
