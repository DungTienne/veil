using Veil.App.Tests.ViewModels.Review;
using Veil.App.ViewModels.Export;
using Veil.Core.Documents.Xls;
using Veil.Core.Metadata;
using Veil.Core.Model;
using Veil.Core.Pipeline;
using Veil.Core.Profiles;
using Xunit;
using static Veil.App.Tests.ViewModels.Review.ReviewTestData;

namespace Veil.App.Tests.ViewModels.Export;

/// <summary>The first step of the export screen: the options, that every change is saved, and the names of the new files.</summary>
public sealed class ExportViewModelOptionsTests : IDisposable
{
    private ExportHarness? _harness;

    public void Dispose() => _harness?.Dispose();

    private async Task<ExportViewModel> CreateAsync(AppSettings? settings = null, int excluded = 0, IReadOnlyList<FileScanResult>? files = null, TimeProvider? clock = null, TimeSpan? saveDelay = null)
    {
        _harness = await ExportHarness.CreateAsync(files, settings, excluded, clock: clock, saveDelay: saveDelay);
        return _harness.ViewModel;
    }

    [Fact]
    public async Task Create_ShowsTheSavedOptionsAsync()
    {
        var settings = AppSettings.Default with
        {
            OutputFolder = OutputFolderMode.BesideSource,
            FileNameSuffix = "_sach",
            VerifyAfterExport = false,
            Metadata = new MetadataOptions(Enabled: true, Authors: false, CompanyManager: true, Comments: false, CustomProperties: true, UnhideSheets: true),
        };

        ExportViewModel export = await CreateAsync(settings);

        Assert.True(export.IsOptions);
        Assert.Equal(OutputFolderMode.BesideSource, export.SelectedFolderChoice.Mode);
        Assert.Equal("_sach", export.FileNameSuffix);
        Assert.False(export.VerifyAfterExport);
        Assert.True(export.MetadataEnabled);
        Assert.False(export.RemoveAuthors);
        Assert.True(export.RemoveCompanyManager);
        Assert.False(export.RemoveComments);
        Assert.True(export.RemoveCustomProperties);
        Assert.True(export.UnhideSheets);
        Assert.Equal(["Thư mục con Veil_cleaned cạnh file gốc", "Cạnh file gốc", "Thư mục khác…"], export.OutputFolderChoices.Select(choice => choice.Label));
    }

    [Fact]
    public async Task Create_DoesNotSaveAnythingByItselfAsync()
    {
        await CreateAsync();

        Assert.False(System.IO.File.Exists(Path.Combine(_harness!.Root, "settings.json")));
    }

    [Fact]
    public async Task OptionChange_IsSavedAtOnceAsync()
    {
        ExportViewModel export = await CreateAsync();

        export.VerifyAfterExport = false;
        export.RemoveCustomProperties = true;
        export.UnhideSheets = true;
        export.SelectedFolderChoice = OutputFolderChoice.For(OutputFolderMode.BesideSource);
        AppSettings saved = await _harness!.LoadSettingsAsync();

        Assert.False(saved.VerifyAfterExport);
        Assert.Equal(OutputFolderMode.BesideSource, saved.OutputFolder);
        Assert.Equal(new MetadataOptions(Enabled: true, Authors: true, CompanyManager: true, Comments: true, CustomProperties: true, UnhideSheets: true), saved.Metadata);
    }

    [Fact]
    public async Task OptionChange_KeepsWhatOtherPartsOfTheSettingsHoldAsync()
    {
        ExportViewModel export = await CreateAsync();
        Assert.True(await _harness!.SettingsService.UpdateAsync(settings => settings with { LastProfileName = "Mẫu", HideValuesInReview = true }, TestContext.Current.CancellationToken));

        export.VerifyAfterExport = false;
        AppSettings saved = await _harness.LoadSettingsAsync();

        Assert.Equal("Mẫu", saved.LastProfileName);
        Assert.True(saved.HideValuesInReview);
    }

    [Fact]
    public async Task MasterSwitchOff_DisablesTheItemsAndHidesTheCommentNoteAsync()
    {
        ExportViewModel export = await CreateAsync();

        Assert.True(export.AreMetadataItemsEnabled);
        Assert.True(export.ShowCommentNote);
        Assert.Equal("Comment và ghi chú ô sẽ bị gỡ khỏi file mới", export.CommentNoteText);
        Assert.StartsWith("Luôn xóa: lịch sử sửa, ảnh xem trước, đường dẫn file", export.AlwaysRemovedNoteText, StringComparison.Ordinal);

        export.MetadataEnabled = false;

        Assert.False(export.AreMetadataItemsEnabled);
        Assert.False(export.ShowCommentNote);
        Assert.StartsWith("Luôn xóa, kể cả khi tắt: ảnh xem trước", export.AlwaysRemovedNoteText, StringComparison.Ordinal);
        Assert.False((await _harness!.LoadSettingsAsync()).Metadata.Enabled);
    }

    [Fact]
    public async Task CommentNote_FollowsTheCommentCheckboxAsync()
    {
        ExportViewModel export = await CreateAsync();

        export.RemoveComments = false;
        Assert.False(export.ShowCommentNote);

        export.RemoveComments = true;
        Assert.True(export.ShowCommentNote);
    }

    [Fact]
    public async Task CustomFolder_PickerCancelled_KeepsThePreviousChoiceAsync()
    {
        ExportViewModel export = await CreateAsync();
        OutputFolderChoice before = export.SelectedFolderChoice;
        _harness!.Picker.Folder = null;

        export.SelectedFolderChoice = OutputFolderChoice.For(OutputFolderMode.Custom);
        await _harness.IdleAsync();

        Assert.Same(before, export.SelectedFolderChoice);
        Assert.False(export.IsCustomFolder);
        Assert.False(System.IO.File.Exists(Path.Combine(_harness.Root, "settings.json")));
        Assert.Equal(["Chọn thư mục lưu file đã làm sạch"], _harness.Picker.FolderTitles);
    }

    [Fact]
    public async Task CustomFolder_PickerThrows_KeepsThePreviousChoiceAsync()
    {
        ExportViewModel export = await CreateAsync(AppSettings.Default with { OutputFolder = OutputFolderMode.BesideSource });
        _harness!.Picker.Failure = new InvalidOperationException("No window");

        export.SelectedFolderChoice = OutputFolderChoice.For(OutputFolderMode.Custom);
        await _harness.IdleAsync();

        Assert.Equal(OutputFolderMode.BesideSource, export.SelectedFolderChoice.Mode);
    }

    [Fact]
    public async Task CustomFolder_Picked_IsSavedAndShownAsync()
    {
        ExportViewModel export = await CreateAsync();
        string folder = Directory.CreateDirectory(Path.Combine(_harness!.Root, "chosen")).FullName;
        _harness.Picker.Folder = folder;

        export.SelectedFolderChoice = OutputFolderChoice.For(OutputFolderMode.Custom);
        await _harness.IdleAsync();
        AppSettings saved = await _harness.LoadSettingsAsync();

        Assert.True(export.IsCustomFolder);
        Assert.Equal(OutputFolderMode.Custom, saved.OutputFolder);
        Assert.Equal(folder, saved.CustomOutputFolder);
        Assert.Equal(folder, export.OutputFolderCaption);
        Assert.Equal([Path.Combine(folder, "a_cleaned.xlsx"), Path.Combine(folder, "b_cleaned.docx")], PredictedPaths(export, folder));
    }

    [Fact]
    public async Task CustomFolder_ChangeButton_CancelledKeepsTheFolderAsync()
    {
        string folder = Path.Combine(Path.GetTempPath(), "veil-export-custom");
        ExportViewModel export = await CreateAsync(AppSettings.Default with { OutputFolder = OutputFolderMode.Custom, CustomOutputFolder = folder });
        _harness!.Picker.Folder = null;

        await export.PickCustomFolderCommand.ExecuteAsync(null);

        Assert.True(export.IsCustomFolder);
        Assert.Equal(folder, export.OutputFolderCaption);
    }

    [Fact]
    public async Task PredictedNames_FollowTheFolderChoiceAsync()
    {
        ExportViewModel export = await CreateAsync();
        string subfolder = Path.Combine(Path.GetDirectoryName(PathOf("a.xlsx"))!, "Veil_cleaned");

        Assert.Equal(["a_cleaned.xlsx", "b_cleaned.docx"], export.Rows.Select(row => row.FileName));
        Assert.Equal(subfolder, export.OutputFolderCaption);

        export.SelectedFolderChoice = OutputFolderChoice.For(OutputFolderMode.BesideSource);
        await _harness!.IdleAsync();

        Assert.Equal(Path.GetDirectoryName(PathOf("a.xlsx")), export.OutputFolderCaption);
    }

    [Fact]
    public async Task PredictedNames_FollowTheSuffixAndTheExampleAsync()
    {
        ExportViewModel export = await CreateAsync();

        export.FileNameSuffix = "_sach";
        await _harness!.IdleAsync();

        Assert.Equal(["a_sach.xlsx", "b_sach.docx"], export.Rows.Select(row => row.FileName));
        Assert.Equal("Ví dụ: a", export.ExampleBeforeText);
        Assert.Equal("_sach", export.ExampleSuffixText);
        Assert.Equal(".xlsx", export.ExampleAfterText);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("a/b")]
    public async Task PredictedNames_BlankOrUnusableSuffix_UseTheDefaultAsync(string suffix)
    {
        ExportViewModel export = await CreateAsync();

        export.FileNameSuffix = suffix;
        await _harness!.IdleAsync();

        Assert.Equal(["a_cleaned.xlsx", "b_cleaned.docx"], export.Rows.Select(row => row.FileName));
        Assert.Equal("_cleaned", export.ExampleSuffixText);
    }

    [Fact]
    public async Task PredictedNames_NameTakenOnTheDisk_GetsANumberButReservesNothingAsync()
    {
        ExportViewModel export = await CreateAsync();
        string folder = Directory.CreateDirectory(Path.Combine(_harness!.Root, "out")).FullName;
        await System.IO.File.WriteAllTextAsync(Path.Combine(folder, "a_cleaned.xlsx"), "x", TestContext.Current.CancellationToken);
        _harness.Picker.Folder = folder;

        export.SelectedFolderChoice = OutputFolderChoice.For(OutputFolderMode.Custom);
        await _harness.IdleAsync();

        Assert.Equal(["a_cleaned (2).xlsx", "b_cleaned.docx"], export.Rows.Select(row => row.FileName));
        Assert.Equal(["a_cleaned.xlsx"], Directory.GetFiles(folder).Select(Path.GetFileName));
    }

    [Fact]
    public async Task PredictedNames_FilesOfSeveralFolders_ShowTheKindOfFolderAsync()
    {
        FileScanResult[] files =
        [
            ReviewTestData.File("one/a.xlsx", [Cell("one/a.xlsx", "S", "A1", FindingKind.Phone, "0912 345 678")], sheets: ["S"]),
            ReviewTestData.File("two/b.docx", [Paragraph("two/b.docx", 1, FindingKind.Email, "x@example.com")]),
        ];
        ExportViewModel export = await CreateAsync(files: files);

        Assert.Equal("Thư mục con Veil_cleaned cạnh từng file gốc", export.OutputFolderCaption);

        export.SelectedFolderChoice = OutputFolderChoice.For(OutputFolderMode.BesideSource);
        await _harness!.IdleAsync();

        Assert.Equal("Cạnh từng file gốc", export.OutputFolderCaption);
    }

    [Fact]
    public async Task Rows_XlsFile_ShowsTheNewExtensionAndWhatIsLostAsync()
    {
        XlsLostContent lost = new(true, Formulas: 3, Comments: 0, DrawingObjects: 0, Hyperlinks: 0, DataValidations: 0, DefinedNames: 0, ChartSheets: 0, HasMacros: false);
        FileScanResult[] files =
        [
            ReviewTestData.File("old.xls", [Cell("old.xls", "S", "A1", FindingKind.Phone, "0912 345 678")], sheets: ["S"], xlsLost: lost),
            ReviewTestData.File("plain.xls", [Cell("plain.xls", "S", "A1", FindingKind.Phone, "0912 345 678")], sheets: ["S"]),
        ];
        ExportViewModel export = await CreateAsync(files: files);

        Assert.Equal("old_cleaned.xlsx", export.Rows[0].FileName);
        Assert.Equal("Sẽ xuất ra .xlsx và mất: 3 công thức.", export.Rows[0].NoteText);
        Assert.Equal("Từ .xls: sẽ xuất ra .xlsx", export.Rows[1].NoteText);
        Assert.Equal(".xlsx", export.ExampleAfterText);
    }

    [Fact]
    public async Task Rows_FileWithoutApprovedValues_IsStillExportedWithANoteAsync()
    {
        ExportViewModel export = await CreateAsync(files: [ReviewTestData.File("empty.docx", [])]);

        Assert.Single(export.Rows);
        Assert.Equal("Không có giá trị nào được xử lý; file vẫn được xuất", export.Rows[0].NoteText);
        Assert.True(export.StartCommand.CanExecute(null));
    }

    [Fact]
    public async Task Rows_ShowTheCountsOfValuesPlacesAndSkippedValuesAsync()
    {
        ExportViewModel export = await CreateAsync();

        // a.xlsx: the phone (3 places, 2 spellings, one value), the email, the id; b.docx: see the sample files.
        ExportFileRowViewModel workbook = export.Rows[0];
        Assert.Equal(workbook.Item.Approved.Count, workbook.OccurrenceCount);
        Assert.Equal(workbook.Item.Approved.Select(ValueGroupKey.For).Distinct().Count(), workbook.ValueCount);
        Assert.Equal(0, workbook.SkippedValueCount);
        Assert.Equal(FileSizeText(workbook.ValueCount), workbook.ValueCountText);
        Assert.Equal("2 file sẽ được xuất", export.FilesTitleText);
        Assert.Equal("Xuất 2 file", export.StartText);
    }

    [Fact]
    public async Task Summary_CountsValuesAndPlacesByKindAsync()
    {
        ExportViewModel export = await CreateAsync();

        int places = export.Request.Items.Sum(item => item.Approved.Count);
        int values = export.Request.Items.SelectMany(item => item.Approved).Select(ValueGroupKey.For).Distinct().Count();

        Assert.Equal(places.ToString("N0", System.Globalization.CultureInfo.GetCultureInfo("vi-VN")), export.TotalOccurrenceCountText);
        Assert.Equal(values.ToString(System.Globalization.CultureInfo.InvariantCulture), export.TotalValueCountText);
        Assert.Equal(["SĐT", "Email", "CCCD/CMND", "Quy tắc riêng"], export.SummaryLines.Select(line => line.Chip.Text));
        Assert.Equal(values, export.SummaryLines.Sum(line => line.ValueCount));
        Assert.Equal(places, export.SummaryLines.Sum(line => line.OccurrenceCount));
    }

    [Fact]
    public async Task ExcludedFiles_ShowTheNoticeAsync()
    {
        ExportViewModel export = await CreateAsync(excluded: 3);

        Assert.True(export.HasExcludedFiles);
        Assert.Equal("3 file chưa được xuất vì còn đang quét hoặc chưa thêm vào màn Duyệt.", export.ExcludedNoticeText);
        Assert.True(export.StartCommand.CanExecute(null));
    }

    [Fact]
    public async Task ExcludedFiles_None_ShowNoNoticeAsync()
    {
        ExportViewModel export = await CreateAsync();

        Assert.False(export.HasExcludedFiles);
    }

    [Fact]
    public async Task Suffix_IsSavedWhenTheTypingStops_NotOnEveryKeyAsync()
    {
        var clock = new ManualTimeProvider();
        ExportViewModel export = await CreateAsync(clock: clock, saveDelay: TimeSpan.FromMilliseconds(400));

        export.FileNameSuffix = "_s";
        export.FileNameSuffix = "_sa";
        export.FileNameSuffix = "_sach";
        clock.Advance(TimeSpan.FromMilliseconds(300));
        Assert.False(System.IO.File.Exists(Path.Combine(_harness!.Root, "settings.json")));

        clock.Advance(TimeSpan.FromMilliseconds(200));
        AppSettings saved = await _harness.LoadSettingsAsync();

        Assert.Equal("_sach", saved.FileNameSuffix);
    }

    [Fact]
    public async Task Suffix_PendingWhenTheUserGoesBack_IsSavedAtOnceAsync()
    {
        var clock = new ManualTimeProvider();
        ExportViewModel export = await CreateAsync(clock: clock, saveDelay: TimeSpan.FromMilliseconds(400));
        int back = 0;
        export.BackRequested += (_, _) => back++;

        export.FileNameSuffix = "_sach";
        export.BackCommand.Execute(null);
        AppSettings saved = await _harness!.LoadSettingsAsync();

        Assert.Equal(1, back);
        Assert.Equal("_sach", saved.FileNameSuffix);
    }

    [Fact]
    public async Task Back_RaisesTheEventAsync()
    {
        ExportViewModel export = await CreateAsync();
        int back = 0;
        export.BackRequested += (_, _) => back++;

        Assert.True(export.BackCommand.CanExecute(null));
        export.BackCommand.Execute(null);

        Assert.Equal(1, back);
    }

    [Fact]
    public async Task PageTexts_AreTheOnesOfTheOptionsStepAsync()
    {
        ExportViewModel export = await CreateAsync();

        Assert.Equal("Xuất file đã làm sạch", export.PageTitle);
        Assert.Equal("Veil ghi ra file mới. File gốc giữ nguyên.", export.PageSubtitle);
        Assert.True(export.IsOptions);
        Assert.False(export.IsRunning);
        Assert.False(export.IsDone);
    }

    private static string[] PredictedPaths(ExportViewModel export, string folder) =>
        [.. export.Rows.Select(row => Path.Combine(folder, row.FileName))];

    private static string FileSizeText(int count) => count.ToString("N0", System.Globalization.CultureInfo.GetCultureInfo("vi-VN"));
}
