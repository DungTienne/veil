using System.Globalization;
using System.Text;
using CommunityToolkit.Mvvm.ComponentModel;
using Veil.App.Resources;
using Veil.Core.Documents.Xls;
using Veil.Core.Pipeline;

namespace Veil.App.ViewModels.Review;

/// <summary>
/// One entry of the file list of the review: "all files", or one scanned file with how many values it holds and how many of
/// them will be processed, and the warnings that belong to the file (what an .xls copy loses, sheets without a header).
/// </summary>
public sealed partial class ReviewFileItemViewModel : ObservableObject
{
    // Parsed once: the strings come from resources, which do not change while the app runs.
    private static readonly CompositeFormat _summaryFormat = CompositeFormat.Parse(Strings.Review_File_Summary_Format);
    private static readonly CompositeFormat _summarySheetsFormat = CompositeFormat.Parse(Strings.Review_File_SummarySheets_Format);
    private static readonly CompositeFormat _xlsLostFormat = CompositeFormat.Parse(Strings.Review_Xls_Lost_Format);
    private static readonly CompositeFormat _formulasFormat = CompositeFormat.Parse(Strings.Review_Xls_Formulas_Format);
    private static readonly CompositeFormat _commentsFormat = CompositeFormat.Parse(Strings.Review_Xls_Comments_Format);
    private static readonly CompositeFormat _drawingsFormat = CompositeFormat.Parse(Strings.Review_Xls_Drawings_Format);
    private static readonly CompositeFormat _hyperlinksFormat = CompositeFormat.Parse(Strings.Review_Xls_Hyperlinks_Format);
    private static readonly CompositeFormat _validationsFormat = CompositeFormat.Parse(Strings.Review_Xls_Validations_Format);
    private static readonly CompositeFormat _namesFormat = CompositeFormat.Parse(Strings.Review_Xls_Names_Format);
    private static readonly CompositeFormat _chartSheetsFormat = CompositeFormat.Parse(Strings.Review_Xls_ChartSheets_Format);
    private static readonly CompositeFormat _withoutHeaderFormat = CompositeFormat.Parse(Strings.CleanFiles_SheetsWithoutHeader_Format);

    private readonly int _sheetCount;

    /// <summary>Initializes the "all files" entry.</summary>
    internal ReviewFileItemViewModel()
    {
        IsAll = true;
        Path = string.Empty;
        FileName = Strings.Review_Files_All_Text;
        FileIndex = -1;
        SummaryText = string.Empty;
    }

    /// <summary>Initializes the entry of a file.</summary>
    /// <param name="fileIndex">Position of the file in the review (the export order).</param>
    /// <param name="result">The scan result of the file.</param>
    internal ReviewFileItemViewModel(int fileIndex, FileScanResult result)
    {
        ArgumentNullException.ThrowIfNull(result);

        FileIndex = fileIndex;
        Path = result.Path;
        FileName = System.IO.Path.GetFileName(result.Path);
        string extension = System.IO.Path.GetExtension(result.Path);
        IsXls = string.Equals(extension, ".xls", StringComparison.OrdinalIgnoreCase);
        FileKind = string.Equals(extension, ".docx", StringComparison.OrdinalIgnoreCase) ? FileItemKind.Word : FileItemKind.Excel;
        Sheets = result.Sheets;
        _sheetCount = result.Sheets.Count;
        AllowedCount = result.AllowedCount;
        XlsLostText = IsXls && result.XlsLost is { HasAny: true } lost ? BuildXlsLostText(lost) : null;
        SheetsWithoutHeaderText = result.SheetsWithoutHeader.Count > 0
            ? string.Format(CultureInfo.CurrentCulture, _withoutHeaderFormat, result.SheetsWithoutHeader.Count)
            : null;
        SummaryText = string.Empty;
    }

    /// <inheritdoc />
    public override string ToString() => FileName; // The text a screen reader reads for the selected item.

    /// <summary>Gets a value indicating whether this is the "all files" entry.</summary>
    public bool IsAll { get; }

    /// <summary>Gets the position of the file in the review; -1 for "all files".</summary>
    public int FileIndex { get; }

    /// <summary>Gets the full path of the file; empty for "all files".</summary>
    public string Path { get; }

    /// <summary>Gets the file name, or "Tất cả file".</summary>
    public string FileName { get; }

    /// <summary>Gets the kind of document, which decides the icon (Excel for "all files", which has its own icon).</summary>
    public FileItemKind FileKind { get; } = FileItemKind.Excel;

    /// <summary>Gets a value indicating whether the icon is the Word icon.</summary>
    public bool IsWord => !IsAll && FileKind == FileItemKind.Word;

    /// <summary>Gets a value indicating whether the icon is the Excel icon.</summary>
    public bool IsExcel => !IsAll && FileKind == FileItemKind.Excel;

    /// <summary>Gets a value indicating whether the file is an old .xls workbook.</summary>
    public bool IsXls { get; }

    /// <summary>Gets the sheets of the workbook in sheet order; empty for other files.</summary>
    public IReadOnlyList<string> Sheets { get; } = [];

    /// <summary>Gets how many findings of this file were on the allowlist already.</summary>
    public int AllowedCount { get; }

    /// <summary>Gets the warning of what the .xlsx copy of an .xls file loses, or null.</summary>
    public string? XlsLostText { get; }

    /// <summary>Gets a value indicating whether <see cref="XlsLostText"/> has text.</summary>
    public bool HasXlsLostText => XlsLostText is not null;

    /// <summary>Gets the note about sheets without a header row, or null.</summary>
    public string? SheetsWithoutHeaderText { get; }

    /// <summary>Gets a value indicating whether <see cref="SheetsWithoutHeaderText"/> has text.</summary>
    public bool HasSheetsWithoutHeaderText => SheetsWithoutHeaderText is not null;

    /// <summary>Gets the number of different values found in the file.</summary>
    [ObservableProperty]
    public partial int ValueCount { get; private set; }

    /// <summary>Gets the number of values that will be processed in the file.</summary>
    [ObservableProperty]
    public partial int ProcessCount { get; private set; }

    /// <summary>Gets the line under the name: <c>2.380 giá trị · 2.100 sẽ xử lý · 28 sheet</c>.</summary>
    [ObservableProperty]
    public partial string SummaryText { get; private set; }

    /// <summary>Takes the counts of the file.</summary>
    /// <param name="valueCount">Different values found in the file.</param>
    /// <param name="processCount">Values with at least one place in the file that will be replaced.</param>
    /// <param name="totalSheets">For "all files": the number of sheets of all workbooks, or 0 to leave it out.</param>
    internal void SetCounts(int valueCount, int processCount, int totalSheets = 0)
    {
        ValueCount = valueCount;
        ProcessCount = processCount;
        int sheets = IsAll ? totalSheets : _sheetCount;
        SummaryText = sheets > 0
            ? string.Format(
                CultureInfo.CurrentCulture,
                _summarySheetsFormat,
                FileSizeFormatter.FormatCount(valueCount),
                FileSizeFormatter.FormatCount(processCount),
                FileSizeFormatter.FormatCount(sheets))
            : string.Format(
                CultureInfo.CurrentCulture,
                _summaryFormat,
                FileSizeFormatter.FormatCount(valueCount),
                FileSizeFormatter.FormatCount(processCount));
    }

    // Only what is lost is listed.
    internal static string BuildXlsLostText(XlsLostContent lost)
    {
        var parts = new List<string>(8);
        AddIfAny(parts, _formulasFormat, lost.Formulas);
        AddIfAny(parts, _commentsFormat, lost.Comments);
        AddIfAny(parts, _drawingsFormat, lost.DrawingObjects);
        AddIfAny(parts, _hyperlinksFormat, lost.Hyperlinks);
        AddIfAny(parts, _validationsFormat, lost.DataValidations);
        AddIfAny(parts, _namesFormat, lost.DefinedNames);
        AddIfAny(parts, _chartSheetsFormat, lost.ChartSheets);
        if (lost.HasMacros)
        {
            parts.Add(Strings.Review_Xls_Macros_Text);
        }

        return string.Format(CultureInfo.CurrentCulture, _xlsLostFormat, string.Join(Strings.Common_ListSeparator_Text, parts));
    }

    private static void AddIfAny(List<string> parts, CompositeFormat format, int count)
    {
        if (count > 0)
        {
            parts.Add(string.Format(CultureInfo.CurrentCulture, format, FileSizeFormatter.FormatCount(count)));
        }
    }
}
