using System.Collections.ObjectModel;
using System.Globalization;
using System.Text;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using Veil.App.Resources;
using Veil.Core.Restoration;

namespace Veil.App.ViewModels.Restore;

// The result of the files restore: counts, the restored files, the codes the AI lost and the codes the key does not know.
public sealed partial class RestoreViewModel
{
    // Parsed once: the strings come from resources, which do not change while the app runs.
    private static readonly CompositeFormat _doneTitleFormat = CompositeFormat.Parse(Strings.Restore_Done_Title_Format);
    private static readonly CompositeFormat _reviewDetailFormat = CompositeFormat.Parse(Strings.Restore_Done_ReviewDetail_Format);
    private static readonly CompositeFormat _lostTitleFormat = CompositeFormat.Parse(Strings.Restore_Done_LostTitle_Format);
    private static readonly CompositeFormat _unknownTitleFormat = CompositeFormat.Parse(Strings.Restore_Done_UnknownTitle_Format);
    private static readonly CompositeFormat _moreCodesFormat = CompositeFormat.Parse(Strings.Restore_Done_MoreCodes_Format);

    // Codes are listed by name (never a value); more than this many are summed up as "+N mã".
    private const int MaxListedCodes = 8;

    /// <summary>Gets the lines of the result table, in the order of the files.</summary>
    public ObservableCollection<RestoreResultRowViewModel> ResultRows { get; } = [];

    /// <summary>Gets the codes of the key the AI lost, as the clean files wrote them (at most the first few).</summary>
    public ObservableCollection<string> LostCodes { get; } = [];

    /// <summary>Gets the codes of the files that the key does not hold (at most the first few).</summary>
    public ObservableCollection<string> UnknownCodes { get; } = [];

    /// <summary>Gets the title of the result: <c>Đã khôi phục 2 file</c>.</summary>
    [ObservableProperty]
    public partial string DoneTitleText { get; private set; } = string.Empty;

    /// <summary>Gets the text under the title: what the result means.</summary>
    [ObservableProperty]
    public partial string DoneSubtitleText { get; private set; } = string.Empty;

    /// <summary>Gets a value indicating whether at least one restored file was written.</summary>
    [ObservableProperty]
    public partial bool HasRestoredFile { get; private set; }

    /// <summary>Gets how many codes were replaced, over all files.</summary>
    [ObservableProperty]
    public partial string RestoredTotalText { get; private set; } = string.Empty;

    /// <summary>Gets the number of bent codes the user decided on.</summary>
    [ObservableProperty]
    public partial string ReviewTotalText { get; private set; } = string.Empty;

    /// <summary>Gets <c>4 đã thay · 1 giữ nguyên</c>.</summary>
    [ObservableProperty]
    public partial string ReviewDetailText { get; private set; } = string.Empty;

    /// <summary>Gets the number of codes the AI lost; "-" when it cannot be told.</summary>
    [ObservableProperty]
    public partial string LostTotalText { get; private set; } = string.Empty;

    /// <summary>Gets the line under the number of lost codes; it says when the number is not complete.</summary>
    [ObservableProperty]
    public partial string LostDetailText { get; private set; } = string.Empty;

    /// <summary>Gets the number of codes the key does not hold.</summary>
    [ObservableProperty]
    public partial string UnknownTotalText { get; private set; } = string.Empty;

    /// <summary>Gets the title of the card of lost codes: <c>14 mã AI làm mất</c>.</summary>
    [ObservableProperty]
    public partial string LostTitleText { get; private set; } = string.Empty;

    /// <summary>Gets the title of the card of unknown codes: <c>2 mã lạ</c>.</summary>
    [ObservableProperty]
    public partial string UnknownTitleText { get; private set; } = string.Empty;

    /// <summary>Gets <c>+8 mã</c> when more lost codes exist than are listed; empty otherwise.</summary>
    [ObservableProperty]
    public partial string LostMoreText { get; private set; } = string.Empty;

    /// <summary>Gets <c>+3 mã</c> when more unknown codes exist than are listed; empty otherwise.</summary>
    [ObservableProperty]
    public partial string UnknownMoreText { get; private set; } = string.Empty;

    /// <summary>Gets a value indicating whether the AI lost codes.</summary>
    [ObservableProperty]
    public partial bool HasLostCodes { get; private set; }

    /// <summary>Gets a value indicating whether the files hold codes the key does not know.</summary>
    [ObservableProperty]
    public partial bool HasUnknownCodes { get; private set; }

    private void ShowResult(RestoreAnalysis analysis, RestoreResult result)
    {
        ResultRows.Clear();
        foreach (RestoreFileResult file in result.Files)
        {
            ResultRows.Add(new RestoreResultRowViewModel(file, _reportText));
        }

        int restoredFiles = result.Files.Count(static file => file.Status == RestoreFileStatus.Restored);
        int accepted = result.Files.Sum(static file => file.AcceptedFuzzyCount);
        int skipped = result.Files.Sum(static file => file.SkippedFuzzyCount);
        int unknown = result.Files.Sum(static file => file.UnknownCount);
        HasRestoredFile = restoredFiles > 0;
        DoneTitleText = restoredFiles > 0
            ? string.Format(CultureInfo.CurrentCulture, _doneTitleFormat, FileSizeFormatter.FormatCount(restoredFiles))
            : Strings.Restore_Done_NoneTitle_Text;
        DoneSubtitleText = restoredFiles > 0 ? Strings.Restore_Done_Subtitle_Text : Strings.Restore_Done_NoneSubtitle_Text;
        RestoredTotalText = FileSizeFormatter.FormatCount(result.TotalRestored);
        ReviewTotalText = FileSizeFormatter.FormatCount(accepted + skipped);
        ReviewDetailText = string.Format(CultureInfo.CurrentCulture, _reviewDetailFormat, FileSizeFormatter.FormatCount(accepted), FileSizeFormatter.FormatCount(skipped));

        LostCodes.Clear();
        foreach (string code in analysis.LostPseudonyms.Take(MaxListedCodes))
        {
            LostCodes.Add(code);
        }

        int lost = analysis.LostPseudonyms.Count;
        HasLostCodes = lost > 0;
        LostTotalText = analysis.LostIsComplete ? FileSizeFormatter.FormatCount(lost) : "-";
        LostDetailText = analysis.LostIsComplete ? Strings.Restore_Done_Lost_Caption_Text : Strings.Restore_Done_LostIncomplete_Caption_Text;
        LostTitleText = string.Format(CultureInfo.CurrentCulture, _lostTitleFormat, FileSizeFormatter.FormatCount(lost));
        LostMoreText = lost > MaxListedCodes ? string.Format(CultureInfo.CurrentCulture, _moreCodesFormat, FileSizeFormatter.FormatCount(lost - MaxListedCodes)) : string.Empty;

        // The unknown codes are written as the AI wrote them; the text of such a code is a code, never an original value.
        string[] unknownCodes = [.. analysis.Files.Where(static file => file.IsRead).SelectMany(static file => file.Unknown).Select(static code => code.Text).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)];
        UnknownCodes.Clear();
        foreach (string code in unknownCodes.Take(MaxListedCodes))
        {
            UnknownCodes.Add(code);
        }

        UnknownTotalText = FileSizeFormatter.FormatCount(unknown);
        HasUnknownCodes = unknown > 0;
        UnknownTitleText = string.Format(CultureInfo.CurrentCulture, _unknownTitleFormat, FileSizeFormatter.FormatCount(unknown));
        UnknownMoreText = unknownCodes.Length > MaxListedCodes ? string.Format(CultureInfo.CurrentCulture, _moreCodesFormat, FileSizeFormatter.FormatCount(unknownCodes.Length - MaxListedCodes)) : string.Empty;

        LogRestoreFinished(restoredFiles, result.Files.Count, result.TotalRestored, accepted, skipped, lost, unknown, result.Elapsed.TotalMilliseconds);
    }

    [RelayCommand]
    private void OpenFile(RestoreResultRowViewModel? row)
    {
        if (row?.OutputPath is not { } path)
        {
            return;
        }

        if (!_shell.OpenFile(path))
        {
            SetNotice(Strings.Restore_Open_Failed_Text, isError: true);
        }
    }

    [RelayCommand]
    private void OpenFolder(RestoreResultRowViewModel? row)
    {
        if (row?.OutputPath is not { } path)
        {
            return;
        }

        if (!_shell.ShowInFolder(path))
        {
            SetNotice(Strings.Restore_OpenFolder_Failed_Text, isError: true);
        }
    }

    // The top button: the folder of the first restored file.
    [RelayCommand]
    private void OpenOutputFolder() => OpenFolder(ResultRows.FirstOrDefault(static row => row.IsRestored));

    // Back to the choice of files and key with the same files, for another key.
    [RelayCommand]
    private void TryAnotherKey()
    {
        ClearResult();
        Stage = RestoreStage.Input;
    }

    [RelayCommand]
    private void NewRestore()
    {
        ClearResult();
        Files.Clear();
        Notice = null;
        Stage = RestoreStage.Input;
        RecomputeSuggestions();
    }

    private void ClearResult()
    {
        ResultRows.Clear();
        LostCodes.Clear();
        UnknownCodes.Clear();
        HasLostCodes = false;
        HasUnknownCodes = false;
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Restore finished: {Restored} of {Files} files written, {Codes} codes replaced ({Accepted} bent codes accepted, {Skipped} skipped), {Lost} lost, {Unknown} unknown, {ElapsedMs} ms")]
    private partial void LogRestoreFinished(int restored, int files, int codes, int accepted, int skipped, int lost, int unknown, double elapsedMs);
}
