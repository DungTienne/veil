using System.Globalization;
using System.Text;
using CommunityToolkit.Mvvm.ComponentModel;
using Veil.App.Resources;
using Veil.App.ViewModels.Review;
using Veil.Core.Documents;
using Veil.Core.Pipeline;

namespace Veil.App.ViewModels.Export;

/// <summary>
/// One file of the export screen. Before the export it shows the name of the new file, how many values will be replaced and
/// what the user should know about the file; while the export runs it shows the step of the file; afterwards it shows the
/// result: replacements, size and what the check of the new file found. Holds counts and names only, never a value.
/// </summary>
public sealed partial class ExportFileRowViewModel : ObservableObject
{
    private static readonly CompositeFormat _failedFormat = CompositeFormat.Parse(Strings.Export_Row_Failed_Format);
    private static readonly CompositeFormat _nameErrorFormat = CompositeFormat.Parse(Strings.Export_Note_NameError_Format);
    private static readonly CompositeFormat _verifyCleanSkippedFormat = CompositeFormat.Parse(Strings.Export_Verify_CleanSkipped_Format);
    private static readonly CompositeFormat _verifyRemainingFormat = CompositeFormat.Parse(Strings.Export_Verify_Remaining_Format);
    private static readonly CompositeFormat _verifyRemainingSkippedFormat = CompositeFormat.Parse(Strings.Export_Verify_RemainingSkipped_Format);
    private static readonly CompositeFormat _sizeFromXlsFormat = CompositeFormat.Parse(Strings.Export_Size_FromXls_Format);
    private static readonly CompositeFormat _remainingNoticeFormat = CompositeFormat.Parse(Strings.Export_Remaining_Notice_Format);
    private static readonly CompositeFormat _showRemainingFormat = CompositeFormat.Parse(Strings.Export_Remaining_Show_Format);

    private readonly IReportText _text;
    private readonly string? _baseNote;

    /// <summary>Initializes the row of one file.</summary>
    /// <param name="index">The position of the file in the export.</param>
    /// <param name="item">The file with the findings that will be replaced.</param>
    /// <param name="text">Gives the texts of the error codes.</param>
    internal ExportFileRowViewModel(int index, FileExportItem item, IReportText text)
    {
        Index = index;
        Item = item;
        _text = text;
        SourcePath = item.File.Path;
        SourceFileName = Path.GetFileName(item.File.Path);
        string extension = Path.GetExtension(item.File.Path);
        IsXls = string.Equals(extension, ".xls", StringComparison.OrdinalIgnoreCase);
        FileKind = string.Equals(extension, ".docx", StringComparison.OrdinalIgnoreCase) ? FileItemKind.Word : FileItemKind.Excel;

        var approvedKeys = new HashSet<ValueGroupKey>();
        foreach (var finding in item.Approved)
        {
            approvedKeys.Add(ValueGroupKey.For(finding));
        }

        var allKeys = new HashSet<ValueGroupKey>();
        foreach (var finding in item.File.Findings)
        {
            allKeys.Add(ValueGroupKey.For(finding));
        }

        ValueCount = approvedKeys.Count;
        OccurrenceCount = item.Approved.Count;

        // A value that is replaced in some places only still counts as processed, not as skipped.
        SkippedValueCount = allKeys.Count(key => !approvedKeys.Contains(key));
        _baseNote = BuildBaseNote(item, IsXls);
        FileName = SourceFileName;
        NoteText = _baseNote;
    }

    /// <summary>Gets the position of the file in the export.</summary>
    public int Index { get; }

    /// <summary>Gets the file with the places that will be replaced.</summary>
    internal FileExportItem Item { get; }

    /// <summary>Gets the full path of the original file.</summary>
    public string SourcePath { get; }

    /// <summary>Gets the name of the original file.</summary>
    public string SourceFileName { get; }

    /// <summary>Gets a value indicating whether the original is an .xls file (the new file is .xlsx).</summary>
    public bool IsXls { get; }

    /// <summary>Gets the kind of document, which decides the icon.</summary>
    public FileItemKind FileKind { get; }

    /// <summary>Gets a value indicating whether the icon is the Word icon.</summary>
    public bool IsWord => FileKind == FileItemKind.Word;

    /// <summary>Gets a value indicating whether the icon is the Excel icon.</summary>
    public bool IsExcel => FileKind == FileItemKind.Excel;

    /// <summary>Gets the number of different values that will be replaced in the file.</summary>
    public int ValueCount { get; }

    /// <summary>Gets the number of places that will be replaced in the file.</summary>
    public int OccurrenceCount { get; }

    /// <summary>Gets the number of different values of the file that stay as they are.</summary>
    public int SkippedValueCount { get; }

    /// <summary>Gets <see cref="ValueCount"/> with the thousands separator.</summary>
    public string ValueCountText => FileSizeFormatter.FormatCount(ValueCount);

    /// <summary>Gets <see cref="OccurrenceCount"/> with the thousands separator.</summary>
    public string OccurrenceCountText => FileSizeFormatter.FormatCount(OccurrenceCount);

    /// <summary>Gets <see cref="SkippedValueCount"/> with the thousands separator.</summary>
    public string SkippedValueCountText => FileSizeFormatter.FormatCount(SkippedValueCount);

    /// <summary>
    /// Gets the name of the new file: the one that is expected before the export (it may get a number when the name is taken
    /// by then), the real one afterwards. Falls back to the name of the original while it is not known.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(RemainingNoticeText))]
    public partial string FileName { get; private set; }

    /// <summary>Gets the full path of the new file; null until the file is written.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanOpen))]
    public partial string? OutputPath { get; private set; }

    /// <summary>Gets what the user should know about the file before the export: the .xls conversion, a file without values, a name that cannot be made; null when there is nothing.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasNote))]
    public partial string? NoteText { get; private set; }

    /// <summary>Gets a value indicating whether <see cref="NoteText"/> has text.</summary>
    public bool HasNote => NoteText is not null;

    /// <summary>Gets a value indicating whether the note is a warning (the new file cannot be written) and not just information.</summary>
    [ObservableProperty]
    public partial bool IsNoteWarning { get; private set; }

    /// <summary>Gets the step of the file while the export runs.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StatusText), nameof(IsWorking))]
    public partial FileExportPhase Phase { get; private set; } = FileExportPhase.Queued;

    /// <summary>Gets how the export of the file ended.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StatusText), nameof(IsWorking), nameof(IsExported), nameof(IsFailed), nameof(IsCancelled), nameof(CanOpen))]
    public partial ExportRowOutcome Outcome { get; private set; }

    /// <summary>Gets the result of the file; null until the file is finished.</summary>
    [ObservableProperty]
    public partial FileExportResult? Result { get; private set; }

    /// <summary>Gets the state of the file as one word or phrase: waiting, writing, checking, done, error, cancelled.</summary>
    public string StatusText => Outcome switch
    {
        ExportRowOutcome.Exported => Strings.Export_Row_Done_Text,
        ExportRowOutcome.Failed => string.Format(CultureInfo.CurrentCulture, _failedFormat, ErrorText(Result?.Error)),
        ExportRowOutcome.Cancelled => Strings.Export_Row_Cancelled_Text,
        ExportRowOutcome.Skipped => _text.FileStatus(FileExportStatus.Skipped),
        _ => Phase switch
        {
            FileExportPhase.Writing => Strings.Export_Row_Writing_Text,
            FileExportPhase.Verifying => Strings.Export_Row_Verifying_Text,
            FileExportPhase.Done => Strings.Export_Row_Done_Text,
            _ => Strings.Export_Row_Queued_Text,
        },
    };

    /// <summary>Gets a value indicating whether the file is being written or checked now.</summary>
    public bool IsWorking => Outcome == ExportRowOutcome.Pending && Phase is FileExportPhase.Writing or FileExportPhase.Verifying;

    /// <summary>Gets a value indicating whether the new file was written.</summary>
    public bool IsExported => Outcome == ExportRowOutcome.Exported;

    /// <summary>Gets a value indicating whether the new file could not be written (or there was nothing to write).</summary>
    public bool IsFailed => Outcome is ExportRowOutcome.Failed or ExportRowOutcome.Skipped;

    /// <summary>Gets a value indicating whether the export of the file was cancelled.</summary>
    public bool IsCancelled => Outcome == ExportRowOutcome.Cancelled;

    /// <summary>Gets a value indicating whether the new file exists and can be opened.</summary>
    public bool CanOpen => IsExported && OutputPath is not null;

    /// <summary>Gets the number of places that were replaced in the new file, with the thousands separator; empty when no file was written.</summary>
    [ObservableProperty]
    public partial string ReplacementCountText { get; private set; } = string.Empty;

    /// <summary>Gets the size of the new file, with a note when it comes from an .xls file; empty when no file was written.</summary>
    [ObservableProperty]
    public partial string SizeText { get; private set; } = string.Empty;

    /// <summary>Gets what the check of the new file found, or why there is no new file.</summary>
    [ObservableProperty]
    public partial string VerificationText { get; private set; } = string.Empty;

    /// <summary>Gets what the check found, for the colour of <see cref="VerificationText"/>.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsVerifyClean), nameof(IsVerifyRemaining), nameof(IsVerifyNotRun), nameof(IsVerifyFailed))]
    public partial RowVerificationKind VerificationKind { get; private set; }

    /// <summary>Gets a value indicating whether the check found nothing left.</summary>
    public bool IsVerifyClean => VerificationKind == RowVerificationKind.Clean;

    /// <summary>Gets a value indicating whether the check found values that were not replaced.</summary>
    public bool IsVerifyRemaining => VerificationKind == RowVerificationKind.Remaining;

    /// <summary>Gets a value indicating whether the check was switched off.</summary>
    public bool IsVerifyNotRun => VerificationKind == RowVerificationKind.NotRun;

    /// <summary>Gets a value indicating whether there is no new file to check.</summary>
    public bool IsVerifyFailed => VerificationKind == RowVerificationKind.Failed;

    /// <summary>Gets the number of values the check found in the new file that were not replaced.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasRemaining), nameof(RemainingNoticeText), nameof(ShowRemainingText))]
    public partial int RemainingCount { get; private set; }

    /// <summary>Gets a value indicating whether the check found values that were not replaced, so they can be listed.</summary>
    public bool HasRemaining => RemainingCount > 0;

    /// <summary>Gets the sentence of the warning: <c>file_cleaned.xlsx còn 2 phát hiện.</c></summary>
    public string RemainingNoticeText => string.Format(CultureInfo.CurrentCulture, _remainingNoticeFormat, FileName, FileSizeFormatter.FormatCount(RemainingCount));

    /// <summary>Gets the text of the button that lists the findings: <c>Xem 2 phát hiện</c>.</summary>
    public string ShowRemainingText => string.Format(CultureInfo.CurrentCulture, _showRemainingFormat, FileSizeFormatter.FormatCount(RemainingCount));

    /// <summary>Takes the name the new file will get (a fresh guess; nothing is reserved).</summary>
    /// <param name="outputPath">The expected path; null when no name can be made.</param>
    /// <param name="error">Why no name can be made.</param>
    internal void SetPrediction(string? outputPath, FileErrorCode? error)
    {
        if (outputPath is not null)
        {
            FileName = Path.GetFileName(outputPath);
            NoteText = _baseNote;
            IsNoteWarning = false;
            return;
        }

        FileName = SourceFileName;
        string nameError = string.Format(CultureInfo.CurrentCulture, _nameErrorFormat, ErrorText(error));
        NoteText = _baseNote is null ? nameError : _baseNote + Strings.Export_Note_Join_Text + nameError;
        IsNoteWarning = true;
    }

    /// <summary>Takes the step the file is in.</summary>
    /// <param name="phase">The step.</param>
    internal void SetPhase(FileExportPhase phase) => Phase = phase;

    /// <summary>Puts the row back to "waiting" (the export could not start).</summary>
    internal void ResetProgress()
    {
        Phase = FileExportPhase.Queued;
        Outcome = ExportRowOutcome.Pending;
        Result = null;
    }

    /// <summary>Takes the result of the file.</summary>
    /// <param name="result">How the export of the file ended.</param>
    internal void SetResult(FileExportResult result)
    {
        Result = result;
        Phase = FileExportPhase.Done;
        OutputPath = result.Status == FileExportStatus.Exported ? result.OutputPath : null;
        if (OutputPath is not null)
        {
            FileName = Path.GetFileName(OutputPath);
        }

        switch (result.Status)
        {
            case FileExportStatus.Exported:
                Outcome = ExportRowOutcome.Exported;
                ReplacementCountText = FileSizeFormatter.FormatCount(result.ReplacementCount);
                SizeText = BuildSizeText(result);
                RemainingCount = result.Verification.Status == VerificationStatus.Remaining ? result.Verification.Remaining.Count : 0;
                (VerificationKind, VerificationText) = BuildVerification(result.Verification);
                break;
            case FileExportStatus.Cancelled:
                Outcome = ExportRowOutcome.Cancelled;
                VerificationKind = RowVerificationKind.Failed;
                VerificationText = Strings.Export_Row_Cancelled_Text;
                break;
            case FileExportStatus.Skipped:
                Outcome = ExportRowOutcome.Skipped;
                VerificationKind = RowVerificationKind.Failed;
                VerificationText = _text.FileStatus(FileExportStatus.Skipped);
                break;
            default:
                Outcome = ExportRowOutcome.Failed;
                VerificationKind = RowVerificationKind.Failed;
                VerificationText = ErrorText(result.Error);
                break;
        }
    }

    private string BuildSizeText(FileExportResult result)
    {
        string size = FileSizeFormatter.Format(result.OutputSize ?? 0);
        return IsXls ? string.Format(CultureInfo.CurrentCulture, _sizeFromXlsFormat, size) : size;
    }

    private static (RowVerificationKind Kind, string Text) BuildVerification(Verification verification)
    {
        int skipped = verification.SkippedFound;
        switch (verification.Status)
        {
            case VerificationStatus.Clean:
                return (
                    RowVerificationKind.Clean,
                    skipped > 0
                        ? string.Format(CultureInfo.CurrentCulture, _verifyCleanSkippedFormat, FileSizeFormatter.FormatCount(skipped))
                        : Strings.Export_Verify_Clean_Text);
            case VerificationStatus.Remaining:
                string count = FileSizeFormatter.FormatCount(verification.Remaining.Count);
                return (
                    RowVerificationKind.Remaining,
                    skipped > 0
                        ? string.Format(CultureInfo.CurrentCulture, _verifyRemainingSkippedFormat, count, FileSizeFormatter.FormatCount(skipped))
                        : string.Format(CultureInfo.CurrentCulture, _verifyRemainingFormat, count));
            default:
                return (RowVerificationKind.NotRun, Strings.Export_Verify_NotRun_Text);
        }
    }

    private string ErrorText(FileErrorCode? code) => code is { } known ? _text.FileError(known) : Strings.Export_Row_UnknownError_Text;

    // What is known before the export: an .xls becomes .xlsx (with what is lost), and a file may have nothing to replace.
    private static string? BuildBaseNote(FileExportItem item, bool isXls)
    {
        var notes = new List<string>(2);
        if (isXls)
        {
            notes.Add(item.File.XlsLost is { IsKnown: true, HasAny: true } lost
                ? ReviewFileItemViewModel.BuildXlsLostText(lost)
                : Strings.Export_Note_Xls_Text);
        }

        if (item.Approved.Count == 0)
        {
            notes.Add(Strings.Export_Note_NoValues_Text);
        }

        return notes.Count == 0 ? null : string.Join(Strings.Export_Note_Join_Text, notes);
    }
}
