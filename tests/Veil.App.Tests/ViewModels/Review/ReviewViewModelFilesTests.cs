using Veil.App.ViewModels.Review;
using Veil.Core.Detection;
using Veil.Core.Model;
using Veil.Core.Pipeline;
using Veil.Core.Profiles;
using Xunit;
using static Veil.App.Tests.ViewModels.Review.ReviewTestData;

namespace Veil.App.Tests.ViewModels.Review;

/// <summary>Files that arrive or leave while the review is open, and the request the export takes.</summary>
public sealed class ReviewViewModelFilesTests : IDisposable
{
    private ReviewHarness? _harness;

    public void Dispose() => _harness?.Dispose();

    private async Task<ReviewViewModel> LoadAsync()
    {
        _harness = await ReviewHarness.LoadedAsync(SampleFiles());
        return _harness.ViewModel;
    }

    private static FileScanResult ThirdFile() => File(
        "c.xlsx",
        [
            Cell("c.xlsx", "Sheet1", "A1", FindingKind.Phone, "0912 345 678"),
            Cell("c.xlsx", "Sheet1", "A2", FindingKind.Email, "new@example.com"),
        ],
        sheets: ["Sheet1"]);

    private static ExportOptions Options() => ExportOptions.FromSettings(AppSettings.Default, 1);

    [Fact]
    public async Task UpdateScannedFiles_FilesNotInTheReview_ArePendingAsync()
    {
        ReviewViewModel review = await LoadAsync();
        FileScanResult third = ThirdFile();

        review.UpdateScannedFiles([.. SampleFiles(), third]);

        Assert.Equal(1, review.PendingFileCount);
        Assert.True(review.HasPendingFiles);
        Assert.Equal("Có thêm 1 file đã quét xong", review.PendingFilesText);
        Assert.True(review.AddPendingFilesCommand.CanExecute(null));

        review.UpdateScannedFiles(SampleFiles());

        Assert.Equal(0, review.PendingFileCount);
        Assert.False(review.AddPendingFilesCommand.CanExecute(null));
    }

    [Fact]
    public async Task AddPendingFiles_MergesThemAndKeepsEveryDecisionAsync()
    {
        ReviewViewModel review = await LoadAsync();
        ValueGroupViewModel phone = review.FilteredGroups[0];
        ValueGroupViewModel email = review.FilteredGroups[1];
        ValueGroupViewModel legacy = review.FilteredGroups[3];
        phone.IsChecked = false;
        review.SelectedGroup = email;
        email.Occurrences[1].IsChecked = false;
        legacy.OverrideChoice = OverrideChoice.For(RedactionMethod.Remove);
        review.SelectedFile = review.Files[1];
        review.UpdateScannedFiles([.. SampleFiles(), ThirdFile()]);

        await review.AddPendingFilesCommand.ExecuteAsync(null);
        await _harness!.IdleAsync();

        Assert.Equal(["Tất cả file", "a.xlsx", "b.docx", "c.xlsx"], review.Files.Select(file => file.FileName));
        Assert.Equal(0, review.PendingFileCount);
        Assert.Equal("a.xlsx", review.SelectedFile.FileName);
        Assert.Equal("3 file · 13 phát hiện, gom thành 7 giá trị khác nhau", review.SubtitleText);

        ValueGroupViewModel phoneAfter = _harness.Row("0912 345 678");
        Assert.Equal(5, phoneAfter.Count);
        Assert.Equal(ValueGroupState.Skip, phoneAfter.State);
        Assert.Equal(0, phoneAfter.SelectedCount);

        ValueGroupViewModel emailAfter = _harness.Row("ha@example.com");
        Assert.Equal(ValueGroupState.Partial, emailAfter.State);
        Assert.Equal(2, emailAfter.SelectedCount);

        ValueGroupViewModel legacyAfter = _harness.Row("025631478");
        Assert.Equal(RedactionMethod.Remove, legacyAfter.OverrideChoice.Method);
        Assert.Equal("(xóa)", legacyAfter.PreviewText);

        Assert.Equal(ValueGroupState.Process, _harness.Row("new@example.com").State);
    }

    [Fact]
    public async Task AddFiles_FilesThatAreInTheReviewAlready_AreIgnoredAsync()
    {
        ReviewViewModel review = await LoadAsync();

        await review.AddFilesAsync(SampleFiles());

        Assert.Equal(3, review.Files.Count);
    }

    [Fact]
    public async Task AddFiles_ValuesOnTheAllowlist_StayOnItAsync()
    {
        ReviewViewModel review = await LoadAsync();
        review.SelectedGroup = review.FilteredGroups[0];
        await review.AlwaysSkipCommand.ExecuteAsync(null);

        await review.AddFilesAsync([ThirdFile()]);

        Assert.Equal(ValueGroupState.Allowlisted, _harness!.Row("0912 345 678").State);
        Assert.Equal(5, _harness.Row("0912 345 678").Count);
    }

    [Fact]
    public async Task AddFiles_AfterUndo_TheValueIsNoLongerOnTheAllowlistAsync()
    {
        ReviewViewModel review = await LoadAsync();
        review.SelectedGroup = review.FilteredGroups[0];
        await review.AlwaysSkipCommand.ExecuteAsync(null);
        await review.UndoNoticeCommand.ExecuteAsync(null);

        await review.AddFilesAsync([ThirdFile()]);

        Assert.Equal(ValueGroupState.Process, _harness!.Row("0912 345 678").State);
    }

    [Fact]
    public async Task RemoveFile_DropsItsPlacesAndTheValuesThatHaveNoneLeftAsync()
    {
        ReviewViewModel review = await LoadAsync();
        review.FilteredGroups[1].IsChecked = false;

        await review.RemoveFileAsync(PathOf("a.xlsx"));
        await _harness!.IdleAsync();

        Assert.Equal(["Tất cả file", "b.docx"], review.Files.Select(file => file.FileName));
        Assert.Equal(["0912 345 678", "ha@example.com", "0987654321"], review.FilteredGroups.Select(group => group.RawValue));
        Assert.Equal(1, _harness.Row("0912 345 678").Count);
        Assert.Equal(ValueGroupState.Skip, _harness.Row("ha@example.com").State);
        Assert.Equal("[SĐT_001]", _harness.Row("0912 345 678").PreviewText);
        Assert.Equal("[SĐT_002]", _harness.Row("0987654321").PreviewText);
        Assert.Equal("1 file · 3 phát hiện, gom thành 3 giá trị khác nhau", review.SubtitleText);
    }

    [Fact]
    public async Task RemoveFile_APlaceThatWasLeft_NoLongerCountsAsAnExceptionAsync()
    {
        ReviewViewModel review = await LoadAsync();
        review.SelectedGroup = review.FilteredGroups[0];
        review.SelectedGroup.Occurrences[0].IsChecked = false;

        await review.RemoveFileAsync(PathOf("a.xlsx"));

        ValueGroupViewModel phone = _harness!.Row("0912 345 678");
        Assert.Equal(ValueGroupState.Process, phone.State);
        Assert.Equal(1, phone.SelectedCount);
    }

    [Fact]
    public async Task RemoveFile_UnknownFile_DoesNothingAsync()
    {
        ReviewViewModel review = await LoadAsync();

        await review.RemoveFileAsync(PathOf("zzz.xlsx"));

        Assert.Equal(3, review.Files.Count);
    }

    [Fact]
    public async Task RemoveFile_TheSelectedFile_GoesBackToAllFilesAsync()
    {
        ReviewViewModel review = await LoadAsync();
        review.SelectedFile = review.Files[1];

        await review.RemoveFileAsync(PathOf("a.xlsx"));

        Assert.True(review.SelectedFile.IsAll);
        Assert.False(review.HasSheetFilter);
    }

    [Fact]
    public async Task BuildExportRequest_ListsTheFilesInOrderWithThePlacesToReplaceAsync()
    {
        ReviewViewModel review = await LoadAsync();

        ExportRequest request = review.BuildExportRequest(Options(), [], []);

        Assert.Equal(["a.xlsx", "b.docx"], request.Items.Select(item => Path.GetFileName(item.File.Path)));
        Assert.Equal([8, 3], request.Items.Select(item => item.Approved.Count));
        Assert.Equal(request.Job.Files, request.Items.Select(item => item.File));
        Assert.Equal("Test", request.Job.Profile.Name);
        Assert.Null(request.Overrides);
        Assert.Equal(Options(), request.Options);
    }

    [Fact]
    public async Task BuildExportRequest_KeepsTheWarningsAboutRulesOfTheScanAsync()
    {
        ReviewViewModel review = await LoadAsync();
        InvalidRule[] invalid = [new InvalidRule("custom.7", CustomRuleError.InvalidRegex)];

        ExportRequest request = review.BuildExportRequest(Options(), invalid, ["custom.9"]);

        Assert.Equal(invalid, request.Job.InvalidRules);
        Assert.Equal(["custom.9"], request.Job.TimedOutRuleIds);
    }

    [Fact]
    public async Task BuildExportRequest_LeavesSkippedValuesAndLeftPlacesOutAsync()
    {
        ReviewViewModel review = await LoadAsync();
        review.FilteredGroups[2].IsChecked = false;
        review.SelectedGroup = review.FilteredGroups[0];
        review.SelectedGroup.Occurrences[3].IsChecked = false;

        ExportRequest request = review.BuildExportRequest(Options(), [], []);

        Assert.Equal([7, 2], request.Items.Select(item => item.Approved.Count));
        Assert.DoesNotContain(request.Items.SelectMany(item => item.Approved), finding => finding.Value == "001095012345");
        Assert.DoesNotContain(request.Items[1].Approved, finding => finding.Kind == FindingKind.Phone && finding.Value == "0912 345 678");
        Assert.All(request.Items, item => Assert.All(item.Approved, finding => Assert.Contains(finding, item.File.Findings)));
    }

    [Fact]
    public async Task BuildExportRequest_IsAcceptedByThePreviewOfTheCoreAsync()
    {
        ReviewViewModel review = await LoadAsync();
        review.FilteredGroups[0].OverrideChoice = OverrideChoice.For(RedactionMethod.Label);

        ExportRequest request = review.BuildExportRequest(Options(), [], []);
        IReadOnlyDictionary<ValueGroupKey, string> preview = ReviewPreview.Compute(request.Job.Profile, request.Items, request.Overrides);

        Assert.Equal(6, preview.Count);
        Assert.Equal("[SĐT]", preview[ValueGroupKey.For(request.Items[0].Approved[0])]);
    }
}
