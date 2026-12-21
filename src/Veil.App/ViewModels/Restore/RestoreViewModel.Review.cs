using System.Collections.ObjectModel;
using System.Globalization;
using System.Text;
using System.Windows.Input;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Veil.App.Resources;
using Veil.App.ViewModels.Review;
using Veil.Core.Restoration;

namespace Veil.App.ViewModels.Restore;

// The review of the codes the AI bent: accept or skip each one (files and pasted text share the rows and the counters).
public sealed partial class RestoreViewModel
{
    // Parsed once: the strings come from resources, which do not change while the app runs.
    private static readonly CompositeFormat _reviewTitleFormat = CompositeFormat.Parse(Strings.Restore_Review_Title_Format);
    private static readonly CompositeFormat _reviewCountsFormat = CompositeFormat.Parse(Strings.Restore_Review_Counts_Format);
    private static readonly CompositeFormat _autoRestoredFormat = CompositeFormat.Parse(Strings.Restore_Review_AutoRestored_Format);

    private int _autoRestoredCodes;
    private int _autoRestoredFiles;

    /// <summary>Gets the codes the AI bent in the files, in the order of the files and of the document.</summary>
    public ObservableCollection<RestoreFuzzyItemViewModel> FuzzyItems { get; } = [];

    /// <summary>Gets how many bent codes of the files are not decided yet.</summary>
    [ObservableProperty]
    public partial int PendingCount { get; private set; }

    /// <summary>Gets how many bent codes of the files will be replaced.</summary>
    [ObservableProperty]
    public partial int AcceptedCount { get; private set; }

    /// <summary>Gets how many bent codes of the files stay as the AI wrote them.</summary>
    [ObservableProperty]
    public partial int SkippedCount { get; private set; }

    /// <summary>Gets the title of the list: <c>Cần xem lại · 5 mã</c>.</summary>
    public string ReviewTitleText => string.Format(CultureInfo.CurrentCulture, _reviewTitleFormat, FileSizeFormatter.FormatCount(FuzzyItems.Count));

    /// <summary>Gets the counts under the title: <c>3 chưa duyệt · 1 sẽ thay · 1 giữ nguyên</c>.</summary>
    public string ReviewCountsText => string.Format(
        CultureInfo.CurrentCulture,
        _reviewCountsFormat,
        FileSizeFormatter.FormatCount(PendingCount),
        FileSizeFormatter.FormatCount(AcceptedCount),
        FileSizeFormatter.FormatCount(SkippedCount));

    /// <summary>Gets the sentence above the list: how many exact codes were restored by themselves and how many are left to review.</summary>
    public string AutoRestoredText => string.Format(
        CultureInfo.CurrentCulture,
        _autoRestoredFormat,
        FileSizeFormatter.FormatCount(_autoRestoredCodes),
        FileSizeFormatter.FormatCount(_autoRestoredFiles),
        FileSizeFormatter.FormatCount(FuzzyItems.Count));

    /// <summary>Gets the accessible name and text of the eye button that hides the proposed values.</summary>
    public string HideValuesText => HideValues ? Strings.Restore_Review_ShowValues_Button : Strings.Restore_Review_HideValues_Button;

    private void BuildFuzzyItems(RestoreAnalysis analysis, PseudonymLookup lookup)
    {
        FuzzyItems.Clear();
        _autoRestoredCodes = 0;
        _autoRestoredFiles = 0;
        foreach (RestoreFileAnalysis file in analysis.Files)
        {
            if (!file.IsRead)
            {
                continue;
            }

            _autoRestoredCodes += file.ExactCount;
            if (file.ExactCount > 0)
            {
                _autoRestoredFiles++;
            }

            string fileName = Path.GetFileName(file.Path);
            foreach (PendingRestoreItem pending in file.Pending)
            {
                if (!lookup.TryGetEntry(pending.Pseudonym, out RecoveryEntry? entry))
                {
                    continue;
                }

                FuzzyItems.Add(new RestoreFuzzyItemViewModel(
                    pending.MatchedText,
                    pending.Pseudonym,
                    entry.Original,
                    pending.Context,
                    fileName,
                    LocationFormatter.Format(pending.Location),
                    pending.Id,
                    pending.InputStart,
                    HideValues));
            }
        }

        RecountDecisions();
    }

    // The counters follow the decisions; one pass over the list, so a click stays cheap even for thousands of codes.
    private void RecountDecisions()
    {
        int pending = 0;
        int accepted = 0;
        int skipped = 0;
        foreach (RestoreFuzzyItemViewModel item in FuzzyItems)
        {
            switch (item.Decision)
            {
                case RestoreFuzzyDecision.Accepted:
                    accepted++;
                    break;
                case RestoreFuzzyDecision.Skipped:
                    skipped++;
                    break;
                default:
                    pending++;
                    break;
            }
        }

        PendingCount = pending;
        AcceptedCount = accepted;
        SkippedCount = skipped;
        OnPropertyChanged(nameof(ReviewTitleText));
        OnPropertyChanged(nameof(ReviewCountsText));
        OnPropertyChanged(nameof(AutoRestoredText));
    }

    [RelayCommand]
    private void AcceptItem(RestoreFuzzyItemViewModel? item) => Decide(item, RestoreFuzzyDecision.Accepted);

    [RelayCommand]
    private void SkipItem(RestoreFuzzyItemViewModel? item) => Decide(item, RestoreFuzzyDecision.Skipped);

    ICommand IFuzzyReviewHost.AcceptItemCommand => AcceptItemCommand;

    ICommand IFuzzyReviewHost.SkipItemCommand => SkipItemCommand;

    private void Decide(RestoreFuzzyItemViewModel? item, RestoreFuzzyDecision decision)
    {
        if (item is null)
        {
            return;
        }

        item.Toggle(decision);
        if (item.FileItemId is null)
        {
            RefreshTextRestore();
            return;
        }

        RecountDecisions();
    }

    [RelayCommand]
    private void AcceptAll()
    {
        foreach (RestoreFuzzyItemViewModel item in FuzzyItems)
        {
            item.Decision = RestoreFuzzyDecision.Accepted;
        }

        RecountDecisions();
    }

    [RelayCommand]
    private void ToggleHideValues()
    {
        HideValues = !HideValues;
    }

    // Back from the review to the choice of files and key: nothing was written, the analysis is dropped.
    [RelayCommand]
    private void BackToInput()
    {
        _analysis = null;
        FuzzyItems.Clear();
        RecountDecisions();
        Stage = RestoreStage.Input;
    }

    // The bent codes the user accepted are replaced; the rest, decided or not, stay as the AI wrote them.
    [RelayCommand]
    private async Task FinishAsync()
    {
        if (_analysis is null)
        {
            return;
        }

        RestoreChoices choices = RestoreChoices.Only(FuzzyItems.Where(static item => item.IsAccepted && item.FileItemId is not null).Select(static item => item.FileItemId!.Value));
        await WriteFilesAsync(choices);
    }
}
