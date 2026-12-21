using System.Globalization;
using System.Text;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using Veil.App.Resources;
using Veil.Core.Model;
using Veil.Core.Pipeline;

namespace Veil.App.ViewModels.Export;

// The result: the numbers of the hero, the report, the new files and their folders, and the list of what was left.
public sealed partial class ExportViewModel
{
    private static readonly CompositeFormat _titleCleanFormat = CompositeFormat.Parse(Strings.Export_Result_Clean_Title_Format);
    private static readonly CompositeFormat _titleNotCheckedFormat = CompositeFormat.Parse(Strings.Export_Result_NotChecked_Title_Format);
    private static readonly CompositeFormat _titleRemainingFormat = CompositeFormat.Parse(Strings.Export_Result_Remaining_Title_Format);
    private static readonly CompositeFormat _titleCancelledFormat = CompositeFormat.Parse(Strings.Export_Result_Cancelled_Title_Format);
    private static readonly CompositeFormat _checkedFormat = CompositeFormat.Parse(Strings.Export_Result_Checked_Format);
    private static readonly CompositeFormat _checkedRemainingFormat = CompositeFormat.Parse(Strings.Export_Result_CheckedRemaining_Format);
    private static readonly CompositeFormat _failedFormat = CompositeFormat.Parse(Strings.Export_Result_Failed_Format);
    private static readonly CompositeFormat _cancelledFormat = CompositeFormat.Parse(Strings.Export_Result_Cancelled_Format);
    private static readonly CompositeFormat _reportSavedFormat = CompositeFormat.Parse(Strings.Export_Report_Saved_Format);
    private static readonly CompositeFormat _remainingTitleFormat = CompositeFormat.Parse(Strings.Export_Remaining_Title_Format);
    private static readonly CompositeFormat _remainingMoreFormat = CompositeFormat.Parse(Strings.Export_Remaining_More_Format);

    private ExportResult? _result;

    /// <summary>Gets the report of the export (names, counts and codes, no value); null until the export has ended or when it could not be built.</summary>
    internal JobReport? Report { get; private set; }

    /// <summary>Gets the result of the export; null until the export has ended.</summary>
    internal ExportResult? Result => _result;

    /// <summary>Gets the title of the result: <c>5 file đã được làm sạch và kiểm chứng</c>.</summary>
    [ObservableProperty]
    public partial string ResultTitle { get; private set; } = string.Empty;

    /// <summary>Gets the line under the title of the result.</summary>
    [ObservableProperty]
    public partial string ResultSubtitle { get; private set; } = string.Empty;

    /// <summary>Gets a value indicating whether something needs the attention of the user (values left, files that failed or were cancelled), so the hero shows a warning and not a shield.</summary>
    [ObservableProperty]
    public partial bool HasIssues { get; private set; }

    /// <summary>Gets the number of new files that were written, as text.</summary>
    [ObservableProperty]
    public partial string ExportedCountText { get; private set; } = "0";

    /// <summary>Gets the number of different values that were replaced in the new files, as text.</summary>
    [ObservableProperty]
    public partial string ProcessedValueCountText { get; private set; } = "0";

    /// <summary>Gets the number of items of hidden information that were removed from the new files, as text.</summary>
    [ObservableProperty]
    public partial string HiddenInfoCountText { get; private set; } = "0";

    /// <summary>Gets how long the export took: <c>14 giây</c>.</summary>
    [ObservableProperty]
    public partial string DurationText { get; private set; } = string.Empty;

    /// <summary>Gets the new files in which the check found values that were not replaced.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasRemainingRows))]
    public partial IReadOnlyList<ExportFileRowViewModel> RemainingRows { get; private set; } = [];

    /// <summary>Gets a value indicating whether <see cref="RemainingRows"/> has files.</summary>
    public bool HasRemainingRows => RemainingRows.Count > 0;

    /// <summary>Gets the folders the new files are in, one entry per folder, in the order of the files.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasOutputFolders), nameof(HasSingleOutputFolder), nameof(HasManyOutputFolders))]
    public partial IReadOnlyList<string> OutputFolders { get; private set; } = [];

    /// <summary>Gets a value indicating whether at least one new file exists, so a folder can be opened.</summary>
    public bool HasOutputFolders => OutputFolders.Count > 0;

    /// <summary>Gets a value indicating whether all new files are in one folder (one button opens it).</summary>
    public bool HasSingleOutputFolder => OutputFolders.Count == 1;

    /// <summary>Gets a value indicating whether the new files are in several folders (the button lists them).</summary>
    public bool HasManyOutputFolders => OutputFolders.Count > 1;

    /// <summary>Gets a value indicating whether the report can be saved.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SaveReportCommand))]
    public partial bool HasReport { get; private set; }

    /// <summary>Gets what happened last to the report or to a file the user tried to open; null when there is nothing to say.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasActionMessage))]
    public partial string? ActionMessage { get; private set; }

    /// <summary>Gets a value indicating whether <see cref="ActionMessage"/> has text.</summary>
    public bool HasActionMessage => ActionMessage is not null;

    /// <summary>Gets a value indicating whether <see cref="ActionMessage"/> is an error and not a confirmation.</summary>
    [ObservableProperty]
    public partial bool IsActionError { get; private set; }

    /// <summary>Gets a value indicating whether the list of values that were not replaced is open.</summary>
    [ObservableProperty]
    public partial bool IsRemainingOpen { get; private set; }

    /// <summary>Gets the file the open list is about; null while it is closed.</summary>
    [ObservableProperty]
    public partial ExportFileRowViewModel? RemainingRow { get; private set; }

    /// <summary>Gets the title of the open list: <c>2 phát hiện còn sót trong file_cleaned.xlsx</c>.</summary>
    [ObservableProperty]
    public partial string RemainingTitleText { get; private set; } = string.Empty;

    /// <summary>Gets the values of the open list (the first ones when there are very many).</summary>
    [ObservableProperty]
    public partial IReadOnlyList<RemainingFindingViewModel> RemainingFindings { get; private set; } = [];

    /// <summary>Gets the line "and N more" when the open list is cut; null otherwise.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasRemainingMore))]
    public partial string? RemainingMoreText { get; private set; }

    /// <summary>Gets a value indicating whether <see cref="RemainingMoreText"/> has text.</summary>
    public bool HasRemainingMore => RemainingMoreText is not null;

    /// <summary>Gets a value indicating whether the values of the open list are hidden behind bullets.</summary>
    [ObservableProperty]
    public partial bool AreRemainingValuesHidden { get; private set; }

    [RelayCommand(CanExecute = nameof(CanSaveReport))]
    private async Task SaveReportAsync()
    {
        JobReport? report = Report;
        if (report is null)
        {
            return;
        }

        string suggestedName = string.Create(
            CultureInfo.InvariantCulture,
            $"Veil_BaoCao_{_timeProvider.GetLocalNow():yyyyMMdd_HHmm}.xlsx");
        string? initialFolder = OutputFolders is [var firstFolder, ..] ? firstFolder : null;
        try
        {
            string? path = await _filePicker.PickSaveFileAsync(suggestedName, initialFolder, _lifetime.Token);
            if (string.IsNullOrWhiteSpace(path))
            {
                return;
            }

            await _reportWriter.WriteAsync(report, path, _reportText, _lifetime.Token);
            SetActionMessage(string.Format(CultureInfo.CurrentCulture, _reportSavedFormat, Path.GetFileName(path)), isError: false);
            LogReportSaved();
        }
        catch (OperationCanceledException)
        {
            // The screen was disposed.
        }
        catch (Exception exception)
        {
            LogReportFailed(exception);
            SetActionMessage(Strings.Export_Report_Failed_Text, isError: true);
        }
    }

    private bool CanSaveReport() => IsDone && HasReport;

    // Without a folder the first folder is opened. A folder with a file of this export opens with the file selected.
    [RelayCommand]
    private async Task OpenFolderAsync(string? folder)
    {
        string? target = string.IsNullOrWhiteSpace(folder) ? (OutputFolders is [var firstFolder, ..] ? firstFolder : null) : folder;
        if (target is null)
        {
            return;
        }

        string? file = Rows
            .Where(row => row.CanOpen && string.Equals(Path.GetDirectoryName(row.OutputPath), target, StringComparison.OrdinalIgnoreCase))
            .Select(row => row.OutputPath)
            .FirstOrDefault();
        bool opened = await Task.Run(() => file is not null ? _shell.ShowInFolder(file) : _shell.OpenFolder(target));
        SetActionMessage(opened ? null : Strings.Export_Open_Failed_Text, isError: !opened);
    }

    [RelayCommand]
    private async Task OpenFileAsync(ExportFileRowViewModel? row)
    {
        if (row?.OutputPath is not { } path)
        {
            return;
        }

        bool opened = await Task.Run(() => _shell.OpenFile(path));
        SetActionMessage(opened ? null : Strings.Export_Open_Failed_Text, isError: !opened);
    }

    [RelayCommand]
    private void ShowRemaining(ExportFileRowViewModel? row)
    {
        if (row?.Result is not { Verification: { Status: VerificationStatus.Remaining } verification })
        {
            return;
        }

        var chips = new Dictionary<string, KindChip>(StringComparer.Ordinal);
        var findings = new List<RemainingFindingViewModel>(Math.Min(verification.Remaining.Count, MaxRemainingShown));
        foreach (Finding finding in verification.Remaining.Take(MaxRemainingShown))
        {
            string name = RemainingKindName(finding);
            string chipKey = string.Concat(finding.Kind.ToString(), "|", name);
            if (!chips.TryGetValue(chipKey, out KindChip? chip))
            {
                chip = new KindChip(finding.Kind, name);
                chips[chipKey] = chip;
            }

            findings.Add(new RemainingFindingViewModel(finding, chip, AreRemainingValuesHidden));
        }

        RemainingRow = row;
        RemainingFindings = findings;
        RemainingTitleText = string.Format(CultureInfo.CurrentCulture, _remainingTitleFormat, FileSizeFormatter.FormatCount(verification.Remaining.Count), row.FileName);
        int more = verification.Remaining.Count - findings.Count;
        RemainingMoreText = more > 0 ? string.Format(CultureInfo.CurrentCulture, _remainingMoreFormat, FileSizeFormatter.FormatCount(more)) : null;
        IsRemainingOpen = true;
    }

    [RelayCommand]
    private void CloseRemaining()
    {
        IsRemainingOpen = false;
        RemainingRow = null;
        RemainingFindings = [];
        RemainingMoreText = null;
    }

    [RelayCommand]
    private void ToggleHideRemainingValues()
    {
        AreRemainingValuesHidden = !AreRemainingValuesHidden;
        foreach (RemainingFindingViewModel finding in RemainingFindings)
        {
            finding.SetHidden(AreRemainingValuesHidden);
        }
    }

    [RelayCommand]
    private void DismissActionMessage() => ActionMessage = null;

    // "Clean other files": the page clears its list and goes back to the empty state.
    [RelayCommand(CanExecute = nameof(IsDone))]
    private void Finish() => Finished?.Invoke(this, EventArgs.Empty);

    private void SetActionMessage(string? message, bool isError)
    {
        ActionMessage = message;
        IsActionError = isError && message is not null;
    }

    // Takes the result: rows, numbers, report and recent files, then shows the result.
    private async Task CompleteAsync(ExportRequest request, ExportResult result)
    {
        _result = result;
        for (int i = 0; i < result.Files.Count; i++)
        {
            Rows[i].SetResult(result.Files[i]);
        }

        FileExportResult[] exported = [.. result.Files.Where(file => file.Status == FileExportStatus.Exported)];
        ExportedCountText = FileSizeFormatter.FormatCount(exported.Length);
        ProcessedValueCountText = FileSizeFormatter.FormatCount(result.DistinctValuesByKind.Values.Sum());
        HiddenInfoCountText = FileSizeFormatter.FormatCount(exported.Sum(file => file.Metadata?.Total ?? 0));
        DurationText = ExportDurationFormatter.Format(result.Duration);
        RemainingRows = [.. Rows.Where(row => row.HasRemaining)];
        OutputFolders =
        [
            .. Rows
                .Where(row => row.CanOpen)
                .Select(row => Path.GetDirectoryName(row.OutputPath))
                .OfType<string>()
                .Distinct(StringComparer.OrdinalIgnoreCase),
        ];
        BuildHero(result, exported);
        int failedCount = result.Files.Count(file => file.Status == FileExportStatus.Failed);
        int cancelledCount = result.Files.Count(file => file.Status == FileExportStatus.Cancelled);
        LogExportFinished(exported.Length, failedCount, cancelledCount);

        // The report is built once; it holds names, counts and codes, never a value.
        try
        {
            Report = await Task.Run(() => ReportBuilder.Build(request.Job, request, result, _timeProvider));
        }
        catch (Exception exception)
        {
            LogReportBuildFailed(exception);
        }

        HasReport = Report is not null;

        // The key of a restorable export is saved before the result is shown, so the result can say whether it is safe.
        IsRecoveryKeySaved = false;
        IsRecoveryKeyMissing = false;
        RecoveryKeyErrorText = null;
        if (result.RecoveryKey is { } recoveryKey)
        {
            await SaveRecoveryKeyAsync(recoveryKey);
        }
        else
        {
            // Allow restore was on, files were written, yet no value became a code (for example the files hold none): there is no key to save, and the result says so.
            IsRecoveryKeyMissing = request.Options.EnableRecovery && exported.Length > 0;
        }

        // The files of this export are the "recent" ones of the next start; saving them is part of the export.
        if (exported.Length > 0)
        {
            string[] sources = [.. exported.Select(file => file.SourcePath)];
            DateTimeOffset now = _timeProvider.GetUtcNow();
            EnqueueSave(settings => settings.WithRecentFiles(sources, now));
        }

        await _saves;
        IsCancelling = false;
        Stage = ExportStage.Done;
    }

    private void BuildHero(ExportResult result, FileExportResult[] exported)
    {
        int total = result.Files.Count;
        int failed = result.Files.Count(file => file.Status is FileExportStatus.Failed or FileExportStatus.Skipped);
        int cancelled = result.Files.Count(file => file.Status == FileExportStatus.Cancelled);
        int checkedCount = exported.Count(file => file.Verification.Status != VerificationStatus.NotRun);
        int cleanCount = exported.Count(file => file.Verification.Status == VerificationStatus.Clean);
        int remainingCount = exported.Count(file => file.Verification.Status == VerificationStatus.Remaining);
        string exportedText = FileSizeFormatter.FormatCount(exported.Length);

        if (cancelled > 0)
        {
            ResultTitle = string.Format(CultureInfo.CurrentCulture, _titleCancelledFormat, exportedText, FileSizeFormatter.FormatCount(total));
        }
        else if (exported.Length == 0)
        {
            ResultTitle = Strings.Export_Result_None_Title_Text;
        }
        else if (remainingCount > 0)
        {
            ResultTitle = string.Format(CultureInfo.CurrentCulture, _titleRemainingFormat, exportedText, FileSizeFormatter.FormatCount(remainingCount));
        }
        else if (checkedCount > 0)
        {
            ResultTitle = string.Format(CultureInfo.CurrentCulture, _titleCleanFormat, exportedText);
        }
        else
        {
            ResultTitle = string.Format(CultureInfo.CurrentCulture, _titleNotCheckedFormat, exportedText);
        }

        var parts = new List<string>(3);
        if (checkedCount > 0)
        {
            string checkedText = FileSizeFormatter.FormatCount(checkedCount);
            parts.Add(remainingCount > 0
                ? string.Format(CultureInfo.CurrentCulture, _checkedRemainingFormat, checkedText, FileSizeFormatter.FormatCount(cleanCount), FileSizeFormatter.FormatCount(remainingCount))
                : string.Format(CultureInfo.CurrentCulture, _checkedFormat, checkedText));
        }
        else if (exported.Length > 0)
        {
            parts.Add(Strings.Export_Result_NotChecked_Text);
        }

        if (failed > 0)
        {
            parts.Add(string.Format(CultureInfo.CurrentCulture, _failedFormat, FileSizeFormatter.FormatCount(failed)));
        }

        if (cancelled > 0)
        {
            parts.Add(string.Format(CultureInfo.CurrentCulture, _cancelledFormat, FileSizeFormatter.FormatCount(cancelled)));
        }

        ResultSubtitle = string.Join(' ', parts);
        HasIssues = remainingCount > 0 || failed > 0 || cancelled > 0;
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Export finished: {Exported} files written, {Failed} failed, {Cancelled} cancelled")]
    private partial void LogExportFinished(int exported, int failed, int cancelled);

    [LoggerMessage(Level = LogLevel.Information, Message = "Report saved")]
    private partial void LogReportSaved();

    [LoggerMessage(Level = LogLevel.Warning, Message = "Saving the report failed")]
    private partial void LogReportFailed(Exception exception);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Building the report failed")]
    private partial void LogReportBuildFailed(Exception exception);
}
