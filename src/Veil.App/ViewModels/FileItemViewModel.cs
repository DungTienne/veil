using System.Globalization;
using System.Text;
using CommunityToolkit.Mvvm.ComponentModel;
using Veil.App.Resources;
using Veil.Core.Documents;
using Veil.Core.Pipeline;

namespace Veil.App.ViewModels;

/// <summary>
/// One file of the clean files page: where it is in the scan, how far it got and what it found, as the texts the row
/// shows. Values found are never held here, only counts. Updated on the UI thread by <see cref="CleanFilesViewModel"/>.
/// </summary>
public sealed partial class FileItemViewModel : ObservableObject
{
    private const string XlsExtension = ".xls";
    private const string DocxExtension = ".docx";

    // Parsed once: the strings come from resources, which do not change while the app runs.
    private static readonly CompositeFormat _detailFormat = CompositeFormat.Parse(Strings.CleanFiles_File_Detail_Format);
    private static readonly CompositeFormat _sheetsFormat = CompositeFormat.Parse(Strings.CleanFiles_Sheets_Format);
    private static readonly CompositeFormat _sheetsProgressFormat = CompositeFormat.Parse(Strings.CleanFiles_SheetsProgress_Format);
    private static readonly CompositeFormat _currentSheetFormat = CompositeFormat.Parse(Strings.CleanFiles_CurrentSheet_Format);
    private static readonly CompositeFormat _withoutHeaderFormat = CompositeFormat.Parse(Strings.CleanFiles_SheetsWithoutHeader_Format);

    // Read on worker threads (the skip callback of the scan), written on the UI thread.
    private volatile bool _isRemoved;

    /// <summary>Initializes a waiting file.</summary>
    /// <param name="path">The full path of the file.</param>
    /// <param name="sizeBytes">The size of the file in bytes.</param>
    public FileItemViewModel(string path, long sizeBytes)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);

        Path = path;
        SizeBytes = sizeBytes;
        FileName = System.IO.Path.GetFileName(path);
        Folder = System.IO.Path.GetDirectoryName(path) ?? string.Empty;

        string extension = System.IO.Path.GetExtension(path);
        IsXls = string.Equals(extension, XlsExtension, StringComparison.OrdinalIgnoreCase);
        FileKind = string.Equals(extension, DocxExtension, StringComparison.OrdinalIgnoreCase) ? FileItemKind.Word : FileItemKind.Excel;

        string detail = string.Format(CultureInfo.CurrentCulture, _detailFormat, Folder, FileSizeFormatter.Format(sizeBytes));
        DetailText = IsXls
            ? string.Format(CultureInfo.CurrentCulture, _detailFormat, detail, Strings.CleanFiles_File_XlsConverted_Text)
            : detail;
    }

    /// <summary>Gets the full path of the file.</summary>
    public string Path { get; }

    /// <summary>Gets the file name with its extension.</summary>
    public string FileName { get; }

    /// <summary>Gets the folder the file is in.</summary>
    public string Folder { get; }

    /// <summary>Gets the size of the file in bytes.</summary>
    public long SizeBytes { get; }

    /// <summary>Gets the line under the file name: folder and size, and a note for .xls files that they are saved as .xlsx.</summary>
    public string DetailText { get; }

    /// <summary>Gets the kind of document, which decides the icon.</summary>
    public FileItemKind FileKind { get; }

    /// <summary>Gets a value indicating whether the icon is the Word icon.</summary>
    public bool IsWord => FileKind == FileItemKind.Word;

    /// <summary>Gets a value indicating whether the icon is the Excel icon.</summary>
    public bool IsExcel => FileKind == FileItemKind.Excel;

    /// <summary>Gets a value indicating whether the file is an old .xls workbook.</summary>
    public bool IsXls { get; }

    /// <summary>
    /// Gets or sets a value indicating whether the file was dropped from the list. Thread-safe: the scan asks it on a worker
    /// thread before it opens the file.
    /// </summary>
    public bool IsRemoved
    {
        get => _isRemoved;
        set => _isRemoved = value;
    }

    /// <summary>Gets where the file is in the scan (<see cref="FileScanState.Queued"/> means waiting).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsWaiting), nameof(IsScanningState), nameof(IsOk), nameof(IsError), nameof(IsCancelled))]
    [NotifyPropertyChangedFor(nameof(StatusText), nameof(SheetText), nameof(CurrentSheetText), nameof(FindingsText))]
    [NotifyPropertyChangedFor(nameof(CanRemove), nameof(SheetsWithoutHeaderText), nameof(MiniProgress), nameof(IsMiniProgressIndeterminate))]
    public partial FileScanState State { get; private set; } = FileScanState.Queued;

    /// <summary>Gets the final result of the file; null until the scan of the file ends. Kept for the review step.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StatusText), nameof(SheetText), nameof(FindingsText), nameof(SheetsWithoutHeaderText))]
    public partial FileScanResult? Result { get; private set; }

    /// <summary>Gets the sheets of the file that are finished while it is scanned.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SheetText), nameof(MiniProgress))]
    public partial int SheetsDone { get; private set; }

    /// <summary>Gets the number of sheets of the file while it is scanned; 0 when not known (documents have no sheets).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SheetText), nameof(MiniProgress), nameof(IsMiniProgressIndeterminate))]
    public partial int SheetsTotal { get; private set; }

    /// <summary>Gets the name of the sheet that was finished last, or null.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CurrentSheetText))]
    public partial string? CurrentSheetName { get; private set; }

    /// <summary>Gets the findings found so far in the file while it is scanned.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(FindingsText))]
    public partial int FindingsSoFar { get; private set; }

    /// <summary>Gets or sets a value indicating whether the whole scan is paused, which changes the text of a scanning file.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StatusText))]
    public partial bool IsPaused { get; set; }

    /// <summary>Gets a value indicating whether the file waits for its turn.</summary>
    public bool IsWaiting => State == FileScanState.Queued;

    /// <summary>Gets a value indicating whether the file is being scanned.</summary>
    public bool IsScanningState => State == FileScanState.Scanning;

    /// <summary>Gets a value indicating whether the file was scanned.</summary>
    public bool IsOk => State == FileScanState.Scanned;

    /// <summary>Gets a value indicating whether the file could not be scanned (the status text says why).</summary>
    public bool IsError => State == FileScanState.Failed;

    /// <summary>Gets a value indicating whether the scan of the file was cancelled.</summary>
    public bool IsCancelled => State == FileScanState.Cancelled;

    /// <summary>Gets a value indicating whether the file may be removed from the list (any file but one being scanned).</summary>
    public bool CanRemove => State != FileScanState.Scanning;

    /// <summary>Gets the status the row shows: waiting, scanning, scanned, cancelled, or the reason it failed.</summary>
    public string StatusText => State switch
    {
        FileScanState.Queued => Strings.CleanFiles_Status_Waiting_Text,
        FileScanState.Scanning => IsPaused ? Strings.CleanFiles_Status_Paused_Text : Strings.CleanFiles_Status_Scanning_Text,
        FileScanState.Scanned => Strings.CleanFiles_Status_Scanned_Text,
        FileScanState.Cancelled => Strings.CleanFiles_Status_Cancelled_Text,
        _ => ErrorText(Result?.Error),
    };

    /// <summary>Gets the sheet column: "12/30 sheet" while scanning, "28 sheet" when done, "-" for documents and unknown.</summary>
    public string SheetText
    {
        get
        {
            if (State == FileScanState.Scanning && SheetsTotal > 0)
            {
                return string.Format(CultureInfo.CurrentCulture, _sheetsProgressFormat, SheetsDone, SheetsTotal);
            }

            return State == FileScanState.Scanned && Result is { Sheets.Count: > 0 } result
                ? string.Format(CultureInfo.CurrentCulture, _sheetsFormat, result.Sheets.Count)
                : Strings.CleanFiles_Sheets_None_Text;
        }
    }

    /// <summary>Gets the sheet that was finished last while the file is scanned, for example <c>Sheet "HN_Q4"</c>; null otherwise.</summary>
    public string? CurrentSheetText =>
        State == FileScanState.Scanning && CurrentSheetName is { Length: > 0 } name
            ? string.Format(CultureInfo.CurrentCulture, _currentSheetFormat, name)
            : null;

    /// <summary>Gets how far the file is, from 0 to 100, as far as the sheets tell (0 when not known).</summary>
    public double MiniProgress => State switch
    {
        FileScanState.Scanned => 100,
        FileScanState.Scanning when SheetsTotal > 0 => Math.Min(100, 100.0 * SheetsDone / SheetsTotal),
        _ => 0,
    };

    /// <summary>Gets a value indicating whether the file is scanned but its progress is not known (a document has no sheets).</summary>
    public bool IsMiniProgressIndeterminate => State == FileScanState.Scanning && SheetsTotal == 0;

    /// <summary>Gets the findings column: the count with a thousands separator, or "-" when there is none to show yet.</summary>
    public string FindingsText => State switch
    {
        FileScanState.Scanned => FileSizeFormatter.FormatCount(Result?.Findings.Count ?? 0),
        FileScanState.Scanning when FindingsSoFar > 0 => FileSizeFormatter.FormatCount(FindingsSoFar),
        _ => Strings.CleanFiles_Sheets_None_Text,
    };

    /// <summary>Gets a small caution line when the file has sheets without a header row, or null.</summary>
    public string? SheetsWithoutHeaderText =>
        State == FileScanState.Scanned && Result is { SheetsWithoutHeader.Count: > 0 } result
            ? string.Format(CultureInfo.CurrentCulture, _withoutHeaderFormat, result.SheetsWithoutHeader.Count)
            : null;

    /// <summary>Applies a progress report of the scan to the file.</summary>
    /// <param name="progress">The report for this file.</param>
    internal void Apply(ScanProgress progress)
    {
        ArgumentNullException.ThrowIfNull(progress);

        if (progress.State == FileScanState.Queued)
        {
            return;
        }

        if (progress.Result is { } result)
        {
            Finish(result);
            return;
        }

        SheetsDone = progress.SheetsDone;
        SheetsTotal = progress.SheetsTotal;
        FindingsSoFar = progress.FindingsSoFar;
        if (progress.CurrentSheetName is not null)
        {
            CurrentSheetName = progress.CurrentSheetName;
        }

        State = progress.State;
    }

    /// <summary>Takes the final result of the scan of this file.</summary>
    /// <param name="result">The result; its status decides the state (scanned, failed or cancelled).</param>
    internal void Finish(FileScanResult result)
    {
        ArgumentNullException.ThrowIfNull(result);

        Result = result;
        SheetsDone = result.Sheets.Count;
        SheetsTotal = result.Sheets.Count;
        FindingsSoFar = result.Findings.Count;
        CurrentSheetName = null;

        // A failed file whose error is "cancelled" is a cancelled file: it is offered for scanning again.
        State = result.Status == FileScanState.Failed && result.Error == FileErrorCode.Cancelled
            ? FileScanState.Cancelled
            : result.Status;
    }

    /// <summary>Marks a file that was waiting as cancelled.</summary>
    internal void MarkCancelled()
    {
        ClearScanData();
        State = FileScanState.Cancelled;
    }

    /// <summary>Puts the file back in the queue and drops everything the last scan found.</summary>
    internal void ResetToWaiting()
    {
        ClearScanData();
        State = FileScanState.Queued;
    }

    private void ClearScanData()
    {
        Result = null;
        SheetsDone = 0;
        SheetsTotal = 0;
        CurrentSheetName = null;
        FindingsSoFar = 0;
    }

    private static string ErrorText(FileErrorCode? code) => code switch
    {
        FileErrorCode.PasswordProtected => Strings.CleanFiles_Error_PasswordProtected_Text,
        FileErrorCode.Locked => Strings.CleanFiles_Error_Locked_Text,
        FileErrorCode.NotFound => Strings.CleanFiles_Error_NotFound_Text,
        FileErrorCode.UnsupportedFormat => Strings.CleanFiles_Error_UnsupportedFormat_Text,

        // Corrupted, and the codes that cannot happen in a scan: "damaged or wrong format" is the nearest honest answer.
        _ => Strings.CleanFiles_Error_Corrupted_Text,
    };
}
