using System.Collections.ObjectModel;
using System.Globalization;
using System.Text;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using Veil.App.Resources;
using Veil.App.ViewModels.Review;
using Veil.Core.Documents;
using Veil.Core.Pipeline;
using Veil.Core.Restoration;

namespace Veil.App.ViewModels.Restore;

// The files mode: collect the files, find their codes, suggest a key, read them with the key, review the bent codes, write the result.
public sealed partial class RestoreViewModel
{
    // Parsed once: the strings come from resources, which do not change while the app runs.
    private static readonly CompositeFormat _filesTitleFormat = CompositeFormat.Parse(Strings.Restore_Files_Title_Format);
    private static readonly CompositeFormat _inventoryFormat = CompositeFormat.Parse(Strings.Restore_Files_Inventory_Format);
    private static readonly CompositeFormat _inventoryNoKeyFormat = CompositeFormat.Parse(Strings.Restore_Files_InventoryNoKey_Format);
    private static readonly CompositeFormat _suggestionFormat = CompositeFormat.Parse(Strings.Restore_Files_Suggestion_Format);
    private static readonly CompositeFormat _restoreButtonFormat = CompositeFormat.Parse(Strings.Restore_Files_Restore_Format);
    private static readonly CompositeFormat _unsupportedFormat = CompositeFormat.Parse(Strings.Restore_Files_Unsupported_Format);
    private static readonly CompositeFormat _readingFormat = CompositeFormat.Parse(Strings.Restore_Progress_Reading_Format);
    private static readonly CompositeFormat _writingFormat = CompositeFormat.Parse(Strings.Restore_Progress_Writing_Format);

    // Adding files and reading them are one at a time.
    private readonly SemaphoreSlim _addGate = new(1, 1);

    private CancellationTokenSource? _runCancellation;
    private RestoreAnalysis? _analysis;
    private IReadOnlySet<string> _allCodes = new HashSet<string>();
    private RestoreKeyViewModel? _bestKey;
    private int _progressDone;

    /// <summary>Gets a value indicating whether files are being read for their codes.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(RestoreCommand))]
    public partial bool IsReadingFiles { get; private set; }

    /// <summary>Gets the line under the title of the file list: how many codes were found and how many the key holds.</summary>
    [ObservableProperty]
    public partial string InventoryText { get; private set; } = string.Empty;

    /// <summary>Gets the suggestion of a key ("Veil gợi ý khóa..."); empty when there is none.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSuggestion))]
    public partial string SuggestionText { get; private set; } = string.Empty;

    /// <summary>Gets the warning that the chosen key holds none of the codes of the files; empty when there is none.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasKeyWarning))]
    public partial string KeyWarningText { get; private set; } = string.Empty;

    /// <summary>Gets the text of the restore button: <c>Khôi phục 2 file</c>, or the request for the password of a locked key.</summary>
    [ObservableProperty]
    public partial string RestoreButtonText { get; private set; } = string.Empty;

    /// <summary>Gets the text of the progress bar: <c>Đang đọc file 2/5</c>.</summary>
    [ObservableProperty]
    public partial string ProgressText { get; private set; } = string.Empty;

    /// <summary>Gets how many files are done in the current read or write.</summary>
    [ObservableProperty]
    public partial double ProgressValue { get; private set; }

    /// <summary>Gets how many files the current read or write has.</summary>
    [ObservableProperty]
    public partial double ProgressMaximum { get; private set; } = 1;

    /// <summary>Gets a value indicating whether the list has files.</summary>
    public bool HasFiles => Files.Count > 0;

    /// <summary>Gets a value indicating whether a key is suggested.</summary>
    public bool HasSuggestion => SuggestionText.Length > 0;

    /// <summary>Gets a value indicating whether the chosen key does not fit the files.</summary>
    public bool HasKeyWarning => KeyWarningText.Length > 0;

    /// <summary>Gets the title of the file list: <c>2 file từ AI</c>.</summary>
    public string FilesTitleText => string.Format(CultureInfo.CurrentCulture, _filesTitleFormat, FileSizeFormatter.FormatCount(Files.Count));

    partial void OnIsReadingFilesChanged(bool value) => UpdateSummaryTexts();

    /// <summary>
    /// Adds the files the user chose or dropped and reads their codes. Folders are searched, unsupported files are left out
    /// (and told), and a file that is listed already is not added twice. This is also the entry point of drag and drop.
    /// </summary>
    /// <param name="paths">The paths the user gave.</param>
    /// <returns>A task that completes when the files are in the list and read.</returns>
    public async Task AddPathsAsync(IEnumerable<string> paths)
    {
        ArgumentNullException.ThrowIfNull(paths);

        List<string> requested = [.. paths];
        if (requested.Count == 0 || Stage != RestoreStage.Input)
        {
            return;
        }

        await InitializeAsync();
        await _addGate.WaitAsync(_lifetime.Token);
        try
        {
            Mode = RestoreMode.Files;
            HashSet<string> existing = Files.Select(static file => file.Path).ToHashSet(StringComparer.OrdinalIgnoreCase);

            // Walking folders and reading sizes is file system work: keep it off the UI thread.
            (CollectedInputFiles collected, List<(string Path, long Size)> sizes) = await Task.Run(() =>
            {
                CollectedInputFiles found = InputFileCollector.Collect(requested, existing);
                return (found, found.Accepted.Select(path => (path, ReadSize(path))).ToList());
            });

            foreach ((string path, long size) in sizes)
            {
                Files.Add(new RestoreFileRowViewModel(path, size));
            }

            if (collected.UnsupportedCount > 0)
            {
                SetNotice(string.Format(CultureInfo.CurrentCulture, _unsupportedFormat, FileSizeFormatter.FormatCount(collected.UnsupportedCount)), isError: false);
            }

            LogFilesAdded(sizes.Count, collected.UnsupportedCount, collected.DuplicateCount);
            UpdateSummaryTexts();
            await ReadNewFilesAsync();
        }
        finally
        {
            _addGate.Release();
        }
    }

    private static long ReadSize(string path)
    {
        try
        {
            return new FileInfo(path).Length;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return 0;
        }
    }

    [RelayCommand(CanExecute = nameof(CanChangeKey))]
    private async Task PickFilesAsync()
    {
        IReadOnlyList<string> paths;
        try
        {
            paths = await _filePicker.PickFilesAsync(_lifetime.Token);
        }
        catch (OperationCanceledException)
        {
            return;
        }
        catch (Exception exception)
        {
            LogPickerFailed(exception);
            return;
        }

        await AddPathsAsync(paths);
    }

    // Finds the exact-shape codes of the files that are new; the key is not needed for this, so the suggestion can come first.
    private async Task ReadNewFilesAsync()
    {
        List<RestoreFileRowViewModel> waiting = [.. Files.Where(static file => file.State == RestoreFileState.Waiting)];
        if (waiting.Count == 0)
        {
            RecomputeSuggestions();
            return;
        }

        IsReadingFiles = true;
        try
        {
            string[] paths = [.. waiting.Select(static file => file.Path)];
            var progress = new UiProgress<RestoreProgress>(this, report =>
            {
                if (report.Phase == RestorePhase.Reading && report.FileIndex < waiting.Count)
                {
                    waiting[report.FileIndex].SetReading();
                }
            });
            CodeInventory inventory = await _restore.InventoryAsync(paths, CreateBatchOptions(), progress, _lifetime.Token);
            for (int i = 0; i < waiting.Count && i < inventory.Files.Count; i++)
            {
                FileCodeInventory file = inventory.Files[i];
                waiting[i].SetInventory(file, file.Error is { } error ? _reportText.FileError(error) : null);
            }

            int failed = inventory.Files.Count(static file => file.Error is not null);
            LogFilesRead(waiting.Count, failed);
        }
        catch (OperationCanceledException)
        {
            // The page was disposed while the files were read.
        }
        catch (Exception exception)
        {
            LogReadFailed(exception);
            foreach (RestoreFileRowViewModel file in waiting.Where(static file => file.State is RestoreFileState.Waiting or RestoreFileState.Reading))
            {
                file.SetInventory(new FileCodeInventory(file.Path, FileErrorCode.Corrupted, new HashSet<string>()), Strings.Restore_Files_ReadFailed_Text);
            }
        }
        finally
        {
            IsReadingFiles = false;
        }

        RecomputeSuggestions();
    }

    [RelayCommand(CanExecute = nameof(CanChangeKey))]
    private void RemoveFile(RestoreFileRowViewModel? file)
    {
        if (file is null || !Files.Remove(file))
        {
            return;
        }

        RecomputeSuggestions();
    }

    [RelayCommand(CanExecute = nameof(CanChangeKey))]
    private void ClearFiles()
    {
        Files.Clear();
        Notice = null;
        RecomputeSuggestions();
    }

    // Ranks the open keys by how many of the codes of the files they hold, and chooses the best one unless the user chose already.
    private void RecomputeSuggestions()
    {
        List<FileCodeInventory> read = [.. Files.Where(static file => file.IsReady && file.Inventory is not null).Select(static file => file.Inventory!)];
        List<RecoveryKeyCandidate> candidates = [.. Keys.Where(static key => key.IsOpen && key.Lookup is not null).Select(static key => new RecoveryKeyCandidate(key.Id, key.Lookup!))];

        foreach (RestoreKeyViewModel key in Keys)
        {
            key.SetMatch(0, 0);
            key.IsBestMatch = false;
        }

        _bestKey = null;
        _allCodes = new HashSet<string>();
        if (read.Count > 0)
        {
            var inventory = new CodeInventory(read);
            _allCodes = inventory.AllCodes;
            if (candidates.Count > 0)
            {
                IReadOnlyList<KeySuggestion> suggestions = RestoreService.SuggestKeys(inventory, candidates);
                foreach (KeySuggestion suggestion in suggestions)
                {
                    Keys.First(key => key.Id == suggestion.KeyId).SetMatch(suggestion.MatchedCount, suggestion.TotalCount);
                }

                if (suggestions.Count > 0 && suggestions[0].MatchedCount > 0)
                {
                    _bestKey = Keys.First(key => key.Id == suggestions[0].KeyId);
                    _bestKey.IsBestMatch = true;
                    if (!_userPickedKey && SelectedKey != _bestKey && Stage == RestoreStage.Input && PromptPassword.Length == 0)
                    {
                        ChooseKey(_bestKey, userPicked: false);
                    }
                }
            }
        }

        UpdateFileMatches();
    }

    // The number of codes of every file that the chosen key holds, and the texts that sum them up.
    private void UpdateFileMatches()
    {
        PseudonymLookup? lookup = SelectedKey is { IsOpen: true } key ? key.Lookup : null;
        foreach (RestoreFileRowViewModel file in Files)
        {
            file.SetMatchedCount(file.IsReady && file.Inventory is { } inventory && lookup is not null
                ? inventory.Codes.Count(code => lookup.TryGetEntry(code, out _))
                : null);
        }

        UpdateSummaryTexts();
    }

    private void UpdateSummaryTexts()
    {
        int ready = Files.Count(static file => file.IsReady);
        bool busy = IsReadingFiles || Files.Any(static file => file.IsBusy);
        PseudonymLookup? lookup = SelectedKey is { IsOpen: true } key ? key.Lookup : null;
        int matched = lookup is null ? 0 : _allCodes.Count(code => lookup.TryGetEntry(code, out _));

        if (busy)
        {
            InventoryText = Strings.Restore_Files_Reading_Text;
        }
        else if (ready == 0)
        {
            InventoryText = string.Empty;
        }
        else if (_allCodes.Count == 0)
        {
            InventoryText = Strings.Restore_Files_NoCodes_Text;
        }
        else if (lookup is null)
        {
            InventoryText = string.Format(CultureInfo.CurrentCulture, _inventoryNoKeyFormat, FileSizeFormatter.FormatCount(_allCodes.Count));
        }
        else
        {
            InventoryText = string.Format(
                CultureInfo.CurrentCulture,
                _inventoryFormat,
                FileSizeFormatter.FormatCount(_allCodes.Count),
                FileSizeFormatter.FormatCount(matched),
                FileSizeFormatter.FormatCount(_allCodes.Count - matched));
        }

        // The suggestion only means something when there is a choice, and only while the suggested key is the one in use.
        SuggestionText = !busy && _bestKey is not null && SelectedKey == _bestKey && Keys.Count(static key => key.IsOpen) > 1
            ? string.Format(CultureInfo.CurrentCulture, _suggestionFormat, _bestKey.Title)
            : string.Empty;
        KeyWarningText = !busy && lookup is not null && _allCodes.Count > 0 && matched == 0 ? Strings.Restore_Files_KeyMismatch_Text : string.Empty;
        RestoreButtonText = SelectedKey is { IsOpen: true } || SelectedKey is null
            ? string.Format(CultureInfo.CurrentCulture, _restoreButtonFormat, FileSizeFormatter.FormatCount(ready))
            : Strings.Restore_Files_RestoreLocked_Button;
        RestoreCommand.NotifyCanExecuteChanged();
    }

    private bool CanRestoreFiles() =>
        Stage == RestoreStage.Input
        && Mode == RestoreMode.Files
        && SelectedKey is { IsOpen: true }
        && !IsReadingFiles
        && !_isUnlocking
        && Files.Any(static file => file.IsReady);

    [RelayCommand(CanExecute = nameof(CanRestoreFiles))]
    private async Task RestoreAsync()
    {
        if (SelectedKey is not { Lookup: { } lookup })
        {
            return;
        }

        string[] paths = [.. Files.Where(static file => file.IsReady).Select(static file => file.Path)];
        Notice = null;
        RestoreAnalysis? analysis = await AnalyzeAsync(paths, lookup);
        if (analysis is null)
        {
            return;
        }

        _analysis = analysis;
        BuildFuzzyItems(analysis, lookup);
        if (FuzzyItems.Count > 0)
        {
            Stage = RestoreStage.Review;
            return;
        }

        await WriteFilesAsync(RestoreChoices.None);
    }

    // Reads the files with the key. Returns null when the user cancelled or the read failed (the page is back at the input step).
    private async Task<RestoreAnalysis?> AnalyzeAsync(string[] paths, PseudonymLookup lookup)
    {
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token);
        _runCancellation = cancellation;
        Stage = RestoreStage.Analyzing;
        StartProgress(paths.Length, string.Format(CultureInfo.CurrentCulture, _readingFormat, 0, paths.Length));
        try
        {
            var progress = new UiProgress<RestoreProgress>(this, report =>
            {
                if (report.Phase == RestorePhase.Read)
                {
                    AdvanceProgress(_readingFormat, paths.Length);
                }
            });
            RestoreAnalysis analysis = await _restore.AnalyzeAsync(paths, lookup, CreateBatchOptions(), progress, cancellation.Token);
            if (cancellation.IsCancellationRequested)
            {
                Stage = RestoreStage.Input;
                SetNotice(Strings.Restore_Cancelled_Text, isError: false);
                return null;
            }

            return analysis;
        }
        catch (OperationCanceledException)
        {
            Stage = RestoreStage.Input;
            return null;
        }
        catch (Exception exception)
        {
            LogAnalyzeFailed(exception);
            Stage = RestoreStage.Input;
            SetNotice(Strings.Restore_Analyze_Failed_Text, isError: true);
            return null;
        }
        finally
        {
            _runCancellation = null;
        }
    }

    private void StartProgress(int total, string text)
    {
        _progressDone = 0;
        ProgressMaximum = Math.Max(1, total);
        ProgressValue = 0;
        ProgressText = text;
    }

    private void AdvanceProgress(CompositeFormat format, int total)
    {
        _progressDone = Math.Min(_progressDone + 1, total);
        ProgressValue = _progressDone;
        ProgressText = string.Format(CultureInfo.CurrentCulture, format, _progressDone, total);
    }

    [RelayCommand]
    private void CancelRun() => _runCancellation?.Cancel();

    // Writes the restored files. The accepted bent codes are replaced; the others stay as the AI wrote them.
    private async Task WriteFilesAsync(RestoreChoices choices)
    {
        RestoreAnalysis analysis = _analysis!;
        int total = analysis.Files.Count;
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token);
        _runCancellation = cancellation;
        Stage = RestoreStage.Restoring;
        StartProgress(total, string.Format(CultureInfo.CurrentCulture, _writingFormat, 0, total));
        try
        {
            var progress = new UiProgress<RestoreProgress>(this, report =>
            {
                if (report.Phase == RestorePhase.Done)
                {
                    AdvanceProgress(_writingFormat, total);
                }
            });
            RestoreResult result = await _restore.RestoreAsync(analysis, choices, CreateBatchOptions(), progress, cancellation.Token);
            ShowResult(analysis, result);
            Stage = RestoreStage.Done;
        }
        catch (OperationCanceledException)
        {
            Stage = RestoreStage.Input;
        }
        catch (Exception exception)
        {
            LogRestoreFailed(exception);
            Stage = RestoreStage.Input;
            SetNotice(Strings.Restore_Restore_Failed_Text, isError: true);
        }
        finally
        {
            _runCancellation = null;
            _analysis = null;
            FuzzyItems.Clear();
            RecountDecisions();
        }
    }

    // Log messages carry counts and codes only, never a file name, a value or a code.
    [LoggerMessage(Level = LogLevel.Information, Message = "Restore: added {Count} files ({Unsupported} unsupported, {Duplicates} duplicates left out)")]
    private partial void LogFilesAdded(int count, int unsupported, int duplicates);

    [LoggerMessage(Level = LogLevel.Information, Message = "Restore: read the codes of {Count} files ({Failed} failed)")]
    private partial void LogFilesRead(int count, int failed);

    [LoggerMessage(Level = LogLevel.Error, Message = "Restore: reading the codes of the files failed unexpectedly")]
    private partial void LogReadFailed(Exception exception);

    [LoggerMessage(Level = LogLevel.Error, Message = "Restore: analyzing the files failed unexpectedly")]
    private partial void LogAnalyzeFailed(Exception exception);

    [LoggerMessage(Level = LogLevel.Error, Message = "Restore: writing the restored files failed unexpectedly")]
    private partial void LogRestoreFailed(Exception exception);
}
