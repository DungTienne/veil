using Veil.App.ViewModels;
using Veil.Core.Documents;
using Veil.Core.Model;
using Veil.Core.Pipeline;
using Xunit;

namespace Veil.App.Tests.ViewModels.CleanFiles;

/// <summary>The texts and flags of one row of the file list.</summary>
public sealed class FileItemViewModelTests
{
    private static readonly string _folder = Path.Combine(Path.GetTempPath(), "Báo cáo");

    private static FileItemViewModel NewItem(string name = "bao-cao.xlsx", long size = 90_177_536) =>
        new(Path.Combine(_folder, name), size);

    private static FileScanResult Result(
        FileScanState status,
        FileErrorCode? error = null,
        int findings = 0,
        string[]? sheets = null,
        string[]? withoutHeader = null)
    {
        Finding[] list = [.. Enumerable.Range(0, findings).Select(i => new Finding(
            new TextLocation("x", i), 0, 1, FindingKind.Phone, "0", Confidence.High, "builtin.phone"))];
        return new FileScanResult(
            "x", null, null, status, error, list, 0, sheets ?? [], withoutHeader ?? [], null, new Dictionary<FindingKind, int>(), TimeSpan.Zero);
    }

    private static ScanProgress Progress(FileScanState state, int done = 0, int total = 0, string? sheet = null, int findings = 0, FileScanResult? result = null) =>
        new(0, state, done, total, sheet, findings, result);

    [Fact]
    public void New_Workbook_ShowsFolderSizeAndExcelIcon()
    {
        FileItemViewModel item = NewItem();

        Assert.Equal("bao-cao.xlsx", item.FileName);
        Assert.Equal(_folder, item.Folder);
        Assert.Equal($"{_folder} · 86 MB", item.DetailText);
        Assert.True(item.IsExcel);
        Assert.False(item.IsWord);
        Assert.False(item.IsXls);
        Assert.Equal(FileItemKind.Excel, item.FileKind);
        Assert.True(item.IsWaiting);
        Assert.Equal("Đang chờ", item.StatusText);
        Assert.True(item.CanRemove);
        Assert.False(item.IsRemoved);
        Assert.Null(item.Result);
    }

    [Fact]
    public void New_OldXls_SaysItWillBeSavedAsXlsx()
    {
        FileItemViewModel item = NewItem("cu.XLS", 2_202_009);

        Assert.Equal($"{_folder} · 2,1 MB · sẽ xuất ra .xlsx", item.DetailText);
        Assert.True(item.IsXls);
        Assert.True(item.IsExcel);
    }

    [Fact]
    public void New_Docx_HasWordIconAndNoSheets()
    {
        FileItemViewModel item = NewItem("hop-dong.docx", 512);

        Assert.True(item.IsWord);
        Assert.Equal($"{_folder} · 512 B", item.DetailText);
        Assert.Equal("-", item.SheetText);
    }

    [Fact]
    public void New_InvalidPath_Throws() => Assert.Throws<ArgumentException>(() => new FileItemViewModel(" ", 1));

    [Fact]
    public void IsRemoved_CanBeSetAndRead()
    {
        FileItemViewModel item = NewItem();

        item.IsRemoved = true;

        Assert.True(item.IsRemoved);
    }

    [Fact]
    public void Apply_WorkbookProgress_ShowsSheetsCurrentSheetAndFindingsSoFar()
    {
        FileItemViewModel item = NewItem();

        item.Apply(Progress(FileScanState.Scanning, 0, 30));
        Assert.True(item.IsScanningState);
        Assert.False(item.CanRemove);
        Assert.Equal("Đang quét", item.StatusText);
        Assert.Equal("0/30 sheet", item.SheetText);
        Assert.Equal("-", item.FindingsText);
        Assert.Null(item.CurrentSheetText);
        Assert.Equal(0, item.MiniProgress);
        Assert.False(item.IsMiniProgressIndeterminate);

        item.Apply(Progress(FileScanState.Scanning, 12, 30, "HN_Q4", 8412));

        Assert.Equal("12/30 sheet", item.SheetText);
        Assert.Equal("Sheet \"HN_Q4\"", item.CurrentSheetText);
        Assert.Equal("8.412", item.FindingsText);
        Assert.Equal(40, item.MiniProgress);

        // A report without a sheet name keeps the last one.
        item.Apply(Progress(FileScanState.Scanning, 12, 30, null, 8500));
        Assert.Equal("Sheet \"HN_Q4\"", item.CurrentSheetText);
    }

    [Fact]
    public void Apply_DocumentScanning_ProgressIsNotKnown()
    {
        FileItemViewModel item = NewItem("a.docx");

        item.Apply(Progress(FileScanState.Scanning));

        Assert.True(item.IsMiniProgressIndeterminate);
        Assert.Equal("-", item.SheetText);
    }

    [Fact]
    public void Apply_Queued_IsIgnored()
    {
        FileItemViewModel item = NewItem();

        item.Apply(Progress(FileScanState.Queued));

        Assert.True(item.IsWaiting);
    }

    [Fact]
    public void Apply_PausedWhileScanning_ChangesTheStatusText()
    {
        FileItemViewModel item = NewItem();
        item.Apply(Progress(FileScanState.Scanning));

        item.IsPaused = true;
        Assert.Equal("Đang tạm dừng", item.StatusText);

        item.IsPaused = false;
        Assert.Equal("Đang quét", item.StatusText);
    }

    [Fact]
    public void Apply_ScannedResult_ShowsSheetCountFindingsAndMissingHeaders()
    {
        FileItemViewModel item = NewItem();
        FileScanResult result = Result(FileScanState.Scanned, findings: 1234, sheets: ["A", "B", "C"], withoutHeader: ["B"]);

        item.Apply(Progress(FileScanState.Scanned, 3, 3, result: result));

        Assert.True(item.IsOk);
        Assert.Same(result, item.Result);
        Assert.Equal("Đã quét", item.StatusText);
        Assert.Equal("3 sheet", item.SheetText);
        Assert.Equal("1.234", item.FindingsText);
        Assert.Equal("1 sheet không tìm thấy dòng tiêu đề", item.SheetsWithoutHeaderText);
        Assert.Equal(100, item.MiniProgress);
        Assert.Null(item.CurrentSheetText);
        Assert.True(item.CanRemove);
    }

    [Fact]
    public void Apply_ScannedWithoutFindings_ShowsZero()
    {
        FileItemViewModel item = NewItem("a.docx");

        item.Apply(Progress(FileScanState.Scanned, result: Result(FileScanState.Scanned)));

        Assert.Equal("0", item.FindingsText);
        Assert.Null(item.SheetsWithoutHeaderText);
        Assert.Equal("-", item.SheetText);
    }

    [Theory]
    [InlineData(FileErrorCode.PasswordProtected, "File có mật khẩu - bỏ qua")]
    [InlineData(FileErrorCode.Locked, "Đang mở trong chương trình khác")]
    [InlineData(FileErrorCode.Corrupted, "File bị hỏng hoặc không đúng định dạng")]
    [InlineData(FileErrorCode.NotFound, "Không tìm thấy file")]
    [InlineData(FileErrorCode.UnsupportedFormat, "Không hỗ trợ loại file")]
    [InlineData(FileErrorCode.SourceChanged, "File bị hỏng hoặc không đúng định dạng")]
    public void Finish_FailedFile_ShowsTheReason(FileErrorCode code, string expected)
    {
        FileItemViewModel item = NewItem();

        item.Finish(Result(FileScanState.Failed, code));

        Assert.True(item.IsError);
        Assert.False(item.IsOk);
        Assert.Equal(expected, item.StatusText);
        Assert.Equal("-", item.FindingsText);
        Assert.Equal("-", item.SheetText);
        Assert.Null(item.SheetsWithoutHeaderText);
    }

    [Fact]
    public void Finish_FailedWithoutCode_ShowsTheGenericError()
    {
        FileItemViewModel item = NewItem();

        item.Finish(Result(FileScanState.Failed));

        Assert.Equal("File bị hỏng hoặc không đúng định dạng", item.StatusText);
    }

    [Fact]
    public void Finish_CancelledResult_IsCancelled()
    {
        FileItemViewModel item = NewItem();

        item.Finish(Result(FileScanState.Cancelled, FileErrorCode.Cancelled));

        Assert.True(item.IsCancelled);
        Assert.Equal("Đã hủy", item.StatusText);
    }

    [Fact]
    public void Finish_FailedWithCancelledCode_CountsAsCancelled()
    {
        FileItemViewModel item = NewItem();

        item.Finish(Result(FileScanState.Failed, FileErrorCode.Cancelled));

        Assert.True(item.IsCancelled);
        Assert.False(item.IsError);
    }

    [Fact]
    public void ResetToWaiting_DropsTheResult()
    {
        FileItemViewModel item = NewItem();
        item.Finish(Result(FileScanState.Scanned, findings: 5, sheets: ["A"]));

        item.ResetToWaiting();

        Assert.True(item.IsWaiting);
        Assert.Null(item.Result);
        Assert.Equal("-", item.FindingsText);
        Assert.Equal("-", item.SheetText);
        Assert.Equal(0, item.MiniProgress);
    }

    [Fact]
    public void MarkCancelled_WaitingFile_IsCancelled()
    {
        FileItemViewModel item = NewItem();

        item.MarkCancelled();

        Assert.True(item.IsCancelled);
        Assert.Equal("Đã hủy", item.StatusText);
    }

    [Fact]
    public void ChangingState_RaisesPropertyChangedForTheDerivedTexts()
    {
        FileItemViewModel item = NewItem();
        List<string?> raised = [];
        item.PropertyChanged += (_, e) => raised.Add(e.PropertyName);

        item.Apply(Progress(FileScanState.Scanning, 1, 2, "S"));

        Assert.Contains(nameof(FileItemViewModel.StatusText), raised);
        Assert.Contains(nameof(FileItemViewModel.SheetText), raised);
        Assert.Contains(nameof(FileItemViewModel.CanRemove), raised);
        Assert.Contains(nameof(FileItemViewModel.MiniProgress), raised);
    }

    [Fact]
    public void Apply_NullProgress_Throws() => Assert.Throws<ArgumentNullException>(() => NewItem().Apply(null!));
}
