using Veil.App.ViewModels;
using Veil.App.ViewModels.Review;
using Veil.Core.Documents.Xls;
using Veil.Core.Model;
using Veil.Core.Pipeline;
using Xunit;
using static Veil.App.Tests.ViewModels.Review.ReviewTestData;

namespace Veil.App.Tests.ViewModels.Review;

/// <summary>Loading the review: the rows, the tiles, the file list, the footer and the preview.</summary>
public sealed class ReviewViewModelLoadTests : IDisposable
{
    private ReviewHarness? _harness;

    public void Dispose() => _harness?.Dispose();

    private async Task<ReviewViewModel> LoadAsync(IReadOnlyList<FileScanResult>? files = null, Profile? profile = null)
    {
        _harness = await ReviewHarness.LoadedAsync(files ?? SampleFiles(), profile);
        return _harness.ViewModel;
    }

    [Fact]
    public async Task Load_GroupsTheValuesMostFrequentFirstAsync()
    {
        ReviewViewModel review = await LoadAsync();

        Assert.False(review.IsLoading);
        Assert.True(review.HasGroups);
        Assert.Equal(
            ["0912 345 678", "ha@example.com", "001095012345", "025631478", "Minh Phát", "0987654321"],
            review.FilteredGroups.Select(group => group.RawValue));
        Assert.Equal("2 file · 11 phát hiện, gom thành 6 giá trị khác nhau", review.SubtitleText);
        Assert.Equal("6", review.FilteredCountText);
    }

    [Fact]
    public async Task Load_ARow_ShowsWhatTheTableNeedsAsync()
    {
        ReviewViewModel review = await LoadAsync();

        ValueGroupViewModel phone = review.FilteredGroups[0];

        Assert.Equal("SĐT", phone.KindChip.Text);
        Assert.True(phone.KindChip.IsPhone);
        Assert.Equal(4, phone.Count);
        Assert.Equal("KH_HaNoi, KH_HCM +1", phone.WhereText);
        Assert.Equal("Xuất hiện 4 lần · 3 nơi · 2 file", phone.SummaryText);
        Assert.Equal("gom cả dạng 0912345678", phone.OtherSpellingsText);
        Assert.Equal("Cao", phone.ConfidenceText);
        Assert.True(phone.IsHighConfidence);
        Assert.True(phone.IsChecked);
        Assert.Equal(ValueGroupState.Process, phone.State);
        Assert.Equal("Đúng định dạng SĐT di động Việt Nam", Assert.Single(phone.ReasonLines));
        Assert.Equal(Confidence.Medium, review.FilteredGroups[3].Confidence);
        Assert.Equal("Tên KH lớn", review.FilteredGroups[4].KindChip.Text);
        Assert.Equal(["Theo quy tắc \"Tên KH lớn\""], review.FilteredGroups[4].ReasonLines);
    }

    [Fact]
    public async Task Load_BuildsTheTilesWithTheirCountsAsync()
    {
        ReviewViewModel review = await LoadAsync();

        Assert.Equal(
            [("Tất cả giá trị", 6), ("SĐT", 2), ("Email", 1), ("Giấy tờ", 2), ("Tài chính", 0), ("Khác", 0), ("Quy tắc riêng", 1), ("Tin cậy trung bình", 2)],
            review.Tiles.Select(tile => (tile.Label, tile.Count)));
        Assert.Equal([true, false, false, false, false, false, false, false], review.Tiles.Select(tile => tile.IsActive));
    }

    [Fact]
    public async Task Load_ListsAllFilesThenEachFileWithItsCountsAsync()
    {
        ReviewViewModel review = await LoadAsync();

        Assert.Equal(["Tất cả file", "a.xlsx", "b.docx"], review.Files.Select(file => file.FileName));
        Assert.Same(review.Files[0], review.SelectedFile);
        Assert.Equal("6 giá trị · 6 sẽ xử lý · 2 sheet", review.Files[0].SummaryText);
        Assert.Equal("5 giá trị · 5 sẽ xử lý · 2 sheet", review.Files[1].SummaryText);
        Assert.Equal("3 giá trị · 3 sẽ xử lý", review.Files[2].SummaryText);
        Assert.True(review.Files[1].IsExcel);
        Assert.True(review.Files[2].IsWord);
        Assert.False(review.Files[0].IsExcel);
    }

    [Fact]
    public async Task Load_ShowsTheFooterCountsAndTheOldAllowlistLineAsync()
    {
        FileScanResult[] files = SampleFiles();
        files[0] = files[0] with { AllowedCount = 5 };
        files[1] = files[1] with { AllowedCount = 2 };
        ReviewViewModel review = await LoadAsync(files);

        Assert.Equal((6, 0, 2), (review.ProcessCount, review.SkipCount, review.MediumCount));
        Assert.Equal("7 lần xuất hiện nằm trong danh sách ngoại lệ, được giữ nguyên", review.AllowedLineText);
        Assert.True(review.HasAllowedLine);
    }

    [Fact]
    public async Task Load_NoAllowedFindings_HasNoAllowlistLineAsync()
    {
        ReviewViewModel review = await LoadAsync();

        Assert.Null(review.AllowedLineText);
        Assert.False(review.HasAllowedLine);
    }

    [Fact]
    public async Task Load_ComputesThePreviewInTheOrderOfTheExportAsync()
    {
        ReviewViewModel review = await LoadAsync();

        Assert.Equal(
            ["[SĐT_001]", "[EMAIL_001]", "************", "*********", "[TÊN_KH_LỚN_001]", "[SĐT_002]"],
            review.FilteredGroups.Select(group => group.PreviewText));
        Assert.All(review.FilteredGroups, group => Assert.False(group.IsExamplePreview));
    }

    [Fact]
    public async Task Load_FilesWithoutFindings_HasNoGroupsAsync()
    {
        ReviewViewModel review = await LoadAsync([File("a.xlsx", [])]);

        Assert.False(review.HasGroups);
        Assert.Empty(review.FilteredGroups);
        Assert.Equal("1 file · 0 phát hiện, gom thành 0 giá trị khác nhau", review.SubtitleText);
    }

    [Fact]
    public async Task Load_AFailedFile_IsNotReviewedAsync()
    {
        FileScanResult failed = File("bad.xlsx", []) with { Status = FileScanState.Failed };
        ReviewViewModel review = await LoadAsync([.. SampleFiles(), failed]);

        Assert.Equal(3, review.Files.Count);
    }

    [Fact]
    public async Task Load_CalledTwice_ReturnsTheSameTaskAsync()
    {
        _harness = new ReviewHarness(SampleFiles());

        Task first = _harness.ViewModel.LoadAsync();
        Task second = _harness.ViewModel.LoadAsync();

        Assert.Same(first, second);
        await first;
    }

    [Fact]
    public async Task FileItem_XlsFile_ListsOnlyWhatIsLostAsync()
    {
        var lost = new XlsLostContent(IsKnown: true, Formulas: 12, Comments: 0, DrawingObjects: 3, Hyperlinks: 0, DataValidations: 0, DefinedNames: 2, ChartSheets: 0, HasMacros: true);
        FileScanResult xls = File(
            "old.xls",
            [Cell("old.xls", "S1", "A1", FindingKind.Phone, "0912345678")],
            sheets: ["S1", "S2"],
            xlsLost: lost,
            sheetsWithoutHeader: ["S2"]);
        ReviewViewModel review = await LoadAsync([xls]);

        ReviewFileItemViewModel item = review.Files[1];

        Assert.True(item.IsXls);
        Assert.Equal("Sẽ xuất ra .xlsx và mất: 12 công thức, 3 hình/đối tượng, 2 tên vùng, macro.", item.XlsLostText);
        Assert.True(item.HasXlsLostText);
        Assert.Equal("1 sheet không tìm thấy dòng tiêu đề", item.SheetsWithoutHeaderText);
    }

    [Fact]
    public async Task FileItem_XlsxFileOrNothingLost_HasNoWarningAsync()
    {
        FileScanResult nothingLost = File("old.xls", [], xlsLost: new XlsLostContent(true, 0, 0, 0, 0, 0, 0, 0, false));
        ReviewViewModel review = await LoadAsync([.. SampleFiles(), nothingLost]);

        Assert.All(review.Files, item => Assert.Null(item.XlsLostText));
        Assert.All(review.Files, item => Assert.False(item.HasSheetsWithoutHeaderText));
    }

    [Fact]
    public async Task Continue_ReviewWithFiles_IsAvailableAndRaisesExportRequestedAsync()
    {
        ReviewViewModel review = await LoadAsync();
        int raised = 0;
        review.ExportRequested += (_, _) => raised++;

        Assert.True(review.IsExportAvailable);
        Assert.True(review.ContinueCommand.CanExecute(null));
        Assert.Equal(string.Empty, review.ContinueToolTip);

        review.ContinueCommand.Execute(null);

        Assert.Equal(1, raised);
    }

    [Fact]
    public async Task Continue_ReviewWithoutFiles_IsDisabledWithATooltipAsync()
    {
        ReviewViewModel review = await LoadAsync([]);

        Assert.False(review.IsExportAvailable);
        Assert.False(review.ContinueCommand.CanExecute(null));
        Assert.Equal("Chưa có file nào để xuất", review.ContinueToolTip);
    }

    [Fact]
    public async Task Back_RaisesTheEventAndKeepsTheStateAsync()
    {
        ReviewViewModel review = await LoadAsync();
        review.FilteredGroups[0].IsChecked = false;
        int raised = 0;
        review.BackRequested += (_, _) => raised++;

        review.BackCommand.Execute(null);

        Assert.Equal(1, raised);
        Assert.False(review.FilteredGroups[0].IsChecked);
    }

    [Fact]
    public async Task Load_FileKindIcons_FollowTheExtensionAsync()
    {
        ReviewViewModel review = await LoadAsync();

        Assert.Equal([FileItemKind.Excel, FileItemKind.Excel, FileItemKind.Word], review.Files.Select(file => file.FileKind));
    }

    [Fact]
    public async Task Load_LargeBatch_StaysUsableAsync()
    {
        // 200,000 findings of 50,000 values: loading, a search, a bulk change and the preview must all finish quickly.
        var findings = new Finding[200_000];
        for (int i = 0; i < findings.Length; i++)
        {
            string phone = "09" + (10_000_000 + (i % 50_000)).ToString("D8", System.Globalization.CultureInfo.InvariantCulture);
            findings[i] = Cell("big.xlsx", $"Sheet{i % 30}", $"A{i + 1}", FindingKind.Phone, phone, sheetIndex: i % 30);
        }

        var watch = System.Diagnostics.Stopwatch.StartNew();
        ReviewViewModel review = await LoadAsync([File("big.xlsx", findings, sheets: [.. Enumerable.Range(0, 30).Select(i => $"Sheet{i}")])]);
        TimeSpan loaded = watch.Elapsed;

        Assert.Equal(50_000, review.FilteredGroups.Count);
        review.SearchText = "0910000123";
        Assert.Single(review.FilteredGroups);
        review.SearchText = string.Empty;
        review.ToggleAllFilteredCommand.Execute(null);
        await _harness!.IdleAsync();

        Assert.Equal(0, review.ProcessCount);
        Assert.Equal(50_000, review.SkipCount);
        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(20), $"loaded in {loaded}, all in {watch.Elapsed}");
    }
}
