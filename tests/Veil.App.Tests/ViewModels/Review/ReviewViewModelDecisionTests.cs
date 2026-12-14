using Veil.App.ViewModels.Review;
using Veil.Core.Model;
using Xunit;
using static Veil.App.Tests.ViewModels.Review.ReviewTestData;

namespace Veil.App.Tests.ViewModels.Review;

/// <summary>What the user decides: rows, single places, the bulk bar, accept, the method of a value, hiding values, the detail pane.</summary>
public sealed class ReviewViewModelDecisionTests : IDisposable
{
    private ReviewHarness? _harness;

    public void Dispose() => _harness?.Dispose();

    private async Task<ReviewViewModel> LoadAsync(IReadOnlyList<Veil.Core.Pipeline.FileScanResult>? files = null)
    {
        _harness = await ReviewHarness.LoadedAsync(files ?? SampleFiles());
        return _harness.ViewModel;
    }

    [Fact]
    public async Task RowCheckbox_Unchecked_LeavesEveryPlaceAndUpdatesTheCountsAsync()
    {
        ReviewViewModel review = await LoadAsync();
        ValueGroupViewModel phone = review.FilteredGroups[0];

        phone.IsChecked = false;
        await _harness!.IdleAsync();

        Assert.Equal(ValueGroupState.Skip, phone.State);
        Assert.False(phone.IsChecked);
        Assert.Equal(0, phone.SelectedCount);
        Assert.Equal("Giữ nguyên", phone.PreviewText);
        Assert.False(phone.ShowsResult);
        Assert.Equal((5, 1), (review.ProcessCount, review.SkipCount));
        Assert.Equal("5 giá trị · 4 sẽ xử lý · 2 sheet", review.Files[1].SummaryText);
        Assert.Equal("3 giá trị · 2 sẽ xử lý", review.Files[2].SummaryText);

        phone.IsChecked = true;

        Assert.Equal(ValueGroupState.Process, phone.State);
        Assert.Equal(4, phone.SelectedCount);
        Assert.Equal((6, 0), (review.ProcessCount, review.SkipCount));
    }

    [Fact]
    public async Task RowCheckbox_Unchecked_NumbersThePseudonymsAgainAsync()
    {
        ReviewViewModel review = await LoadAsync();

        review.FilteredGroups[0].IsChecked = false;
        await _harness!.IdleAsync();

        Assert.Equal("[SĐT_001]", review.FilteredGroups[5].PreviewText);
    }

    [Fact]
    public async Task OccurrenceCheckbox_OnePlaceLeft_MakesTheRowPartialAsync()
    {
        ReviewViewModel review = await LoadAsync();
        ValueGroupViewModel phone = review.FilteredGroups[0];
        review.SelectedGroup = phone;

        phone.Occurrences[1].IsChecked = false;
        await _harness!.IdleAsync();

        Assert.Equal(ValueGroupState.Partial, phone.State);
        Assert.True(phone.IsPartial);
        Assert.Null(phone.IsChecked);
        Assert.Equal(3, phone.SelectedCount);
        Assert.Equal("Một phần · 3/4 vị trí", phone.StatusText);
        Assert.True(phone.ShowsResult);
        Assert.False(phone.Occurrences[1].IsChecked);
        Assert.True(phone.Occurrences[0].IsChecked);
        Assert.Equal((6, 0), (review.ProcessCount, review.SkipCount));
        Assert.Null(review.AllFilteredChecked);
    }

    [Fact]
    public async Task OccurrenceCheckbox_AllPlacesLeft_MakesTheRowSkippedAndBackAgainProcessedAsync()
    {
        ReviewViewModel review = await LoadAsync();
        ValueGroupViewModel email = review.FilteredGroups[1];
        review.SelectedGroup = email;

        foreach (OccurrenceViewModel occurrence in email.Occurrences)
        {
            occurrence.IsChecked = false;
        }

        Assert.Equal(ValueGroupState.Skip, email.State);

        email.Occurrences[0].IsChecked = true;
        Assert.Equal(ValueGroupState.Partial, email.State);

        foreach (OccurrenceViewModel occurrence in email.Occurrences)
        {
            occurrence.IsChecked = true;
        }

        Assert.Equal(ValueGroupState.Process, email.State);
    }

    [Fact]
    public async Task RowCheckbox_AfterSomePlacesWereLeft_ReplacesAllPlacesAgainAsync()
    {
        ReviewViewModel review = await LoadAsync();
        ValueGroupViewModel phone = review.FilteredGroups[0];
        review.SelectedGroup = phone;
        phone.Occurrences[0].IsChecked = false;

        phone.IsChecked = true;

        Assert.Equal(ValueGroupState.Process, phone.State);
        Assert.All(phone.Occurrences, occurrence => Assert.True(occurrence.IsChecked));
    }

    [Fact]
    public async Task Bulk_SelectedRows_AreProcessedAndSkippedTogetherAsync()
    {
        ReviewViewModel review = await LoadAsync();
        Assert.False(review.HasBulkSelection);
        Assert.False(review.BulkSkipCommand.CanExecute(null));

        review.SelectedGroups.Add(review.FilteredGroups[0]);
        Assert.False(review.HasBulkSelection);
        review.SelectedGroups.Add(review.FilteredGroups[2]);
        review.SelectedGroups.Add(review.FilteredGroups[3]);

        Assert.True(review.HasBulkSelection);
        Assert.Equal("3 giá trị đang chọn", review.BulkCountText);

        review.BulkSkipCommand.Execute(null);
        await _harness!.IdleAsync();

        Assert.Equal([ValueGroupState.Skip, ValueGroupState.Process, ValueGroupState.Skip, ValueGroupState.Skip, ValueGroupState.Process, ValueGroupState.Process], review.FilteredGroups.Select(group => group.State));
        Assert.Equal((3, 3), (review.ProcessCount, review.SkipCount));

        review.BulkProcessCommand.Execute(null);

        Assert.All(review.FilteredGroups, group => Assert.Equal(ValueGroupState.Process, group.State));
    }

    [Fact]
    public async Task AcceptHighConfidence_SelectsTheHighValuesAndLeavesTheOthersAsync()
    {
        ReviewViewModel review = await LoadAsync();
        foreach (ValueGroupViewModel group in review.FilteredGroups)
        {
            group.IsChecked = false;
        }

        review.AcceptHighConfidenceCommand.Execute(null);
        await _harness!.IdleAsync();

        Assert.Equal(
            ["0912 345 678", "ha@example.com", "001095012345", "Minh Phát"],
            review.FilteredGroups.Where(group => group.IsProcess).Select(group => group.RawValue));
        Assert.Equal([ValueGroupState.Skip, ValueGroupState.Skip], review.FilteredGroups.Where(group => !group.IsHighConfidence).Select(group => group.State));
        Assert.Equal(4, review.ProcessCount);
    }

    [Fact]
    public async Task ToggleAllFiltered_FollowsTheStateOfTheHeaderCheckboxAsync()
    {
        ReviewViewModel review = await LoadAsync();
        Assert.True(review.AllFilteredChecked);
        review.SelectTileCommand.Execute(review.Tiles[1]);

        review.ToggleAllFilteredCommand.Execute(null);

        Assert.False(review.AllFilteredChecked);
        Assert.Equal(["Skip", "Skip"], review.FilteredGroups.Select(group => group.State.ToString()));
        Assert.Equal(4, review.ProcessCount);

        review.FilteredGroups[0].IsChecked = true;
        Assert.Null(review.AllFilteredChecked);

        review.ToggleAllFilteredCommand.Execute(null);
        Assert.True(review.AllFilteredChecked);
        Assert.Equal(6, review.ProcessCount);
    }

    [Fact]
    public async Task SkipThisAndProcessThis_ActOnTheValueOfTheDetailPaneAsync()
    {
        ReviewViewModel review = await LoadAsync();
        review.SelectedGroup = review.FilteredGroups[1];

        review.SkipThisCommand.Execute(null);
        Assert.Equal(ValueGroupState.Skip, review.FilteredGroups[1].State);

        review.ProcessThisCommand.Execute(null);
        Assert.Equal(ValueGroupState.Process, review.FilteredGroups[1].State);
    }

    [Fact]
    public async Task SelectedGroup_LoadsTheFirstPlacesWithTheirLocationAndContextAsync()
    {
        ReviewViewModel review = await LoadAsync();

        review.SelectedGroup = review.FilteredGroups[0];

        ObservableCollectionHelper.AssertTexts(
            review.SelectedGroup.Occurrences.Select(occurrence => occurrence.LocationText),
            "KH_HaNoi!A1",
            "KH_HaNoi!A2",
            "KH_HCM!A1",
            "Thân văn bản · đoạn 4");
        OccurrenceViewModel first = review.SelectedGroup.Occurrences[0];
        Assert.Equal("a.xlsx", first.FileName);
        Assert.Equal("SĐT: ", first.BeforeText);
        Assert.Equal("0912 345 678", first.ValueText);
        Assert.Equal(" Nguyễn Thu Hà", first.AfterText);
        Assert.Equal(["SĐT: ", "0912 345 678", " Nguyễn Thu Hà"], first.ContextPieces.Select(piece => piece.Text));
        Assert.Equal([false, true, false], first.ContextPieces.Select(piece => piece.IsReplacement));
        Assert.True(review.SelectedGroup.ShowFileNames);
        Assert.Equal("1-4 / 4", review.SelectedGroup.OccurrenceRangeText);
        Assert.False(review.SelectedGroup.HasMoreOccurrences);
    }

    [Fact]
    public async Task Occurrence_ContextThatWasCut_GetsEllipsesAsync()
    {
        var finding = new Finding(new XlsxLocation(PathOf("a.xlsx"), 0, "S1", XlsxPart.Cell, "A1"), 0, 10, FindingKind.Phone, "0912345678", Confidence.High, PhoneRule)
        {
            Context = new FindingContext("gọi cho", "nhé", CutBefore: true, CutAfter: true),
        };
        ReviewViewModel review = await LoadAsync([File("a.xlsx", [finding], sheets: ["S1"])]);

        review.SelectedGroup = review.FilteredGroups[0];
        OccurrenceViewModel occurrence = review.SelectedGroup.Occurrences[0];

        Assert.Equal("…gọi cho ", occurrence.BeforeText);
        Assert.Equal(" nhé…", occurrence.AfterText);
    }

    [Fact]
    public async Task Occurrence_DeletedText_HasANoteAsync()
    {
        var finding = new Finding(
            new DocxLocation(PathOf("b.docx"), DocxPart.Body, 0, 0, DocxContent.DeletedText),
            0,
            10,
            FindingKind.Phone,
            "0912345678",
            Confidence.High,
            PhoneRule);
        ReviewViewModel review = await LoadAsync([File("b.docx", [finding])]);

        review.SelectedGroup = review.FilteredGroups[0];
        OccurrenceViewModel occurrence = review.SelectedGroup.Occurrences[0];

        Assert.True(occurrence.IsDeletedText);
        Assert.Equal("Chữ bị xóa (theo dõi thay đổi), sẽ bị gỡ khỏi file mới", occurrence.DeletedNote);
        Assert.Equal(string.Empty, occurrence.BeforeText);
    }

    [Fact]
    public async Task ShowMoreOccurrences_LoadsPagesOfFiftyAsync()
    {
        Finding[] findings = [.. Enumerable.Range(1, 120).Select(row => Cell("a.xlsx", "S1", $"A{row}", FindingKind.Phone, "0912345678"))];
        ReviewViewModel review = await LoadAsync([File("a.xlsx", findings, sheets: ["S1"])]);
        review.SelectedGroup = review.FilteredGroups[0];
        ValueGroupViewModel group = review.SelectedGroup;

        Assert.Equal(50, group.Occurrences.Count);
        Assert.Equal("1-50 / 120", group.OccurrenceRangeText);
        Assert.True(group.HasMoreOccurrences);
        Assert.False(group.ShowFileNames);

        review.ShowMoreOccurrencesCommand.Execute(null);
        Assert.Equal(100, group.Occurrences.Count);
        Assert.Equal("A100", group.Occurrences[99].LocationText.Split('!')[1]);

        group.ShowMoreOccurrencesCommand.Execute(null);
        Assert.Equal(120, group.Occurrences.Count);
        Assert.Equal("1-120 / 120", group.OccurrenceRangeText);
        Assert.False(group.HasMoreOccurrences);
        Assert.False(group.ShowMoreOccurrencesCommand.CanExecute(null));
    }

    [Fact]
    public async Task ToggleHideValues_MasksTheValuesTheirSpellingsAndTheContextAsync()
    {
        ReviewViewModel review = await LoadAsync();
        ValueGroupViewModel phone = review.FilteredGroups[0];
        review.SelectedGroup = phone;

        review.ToggleHideValuesCommand.Execute(null);

        Assert.True(review.AreValuesHidden);
        Assert.Equal("•••• ••• •••", phone.DisplayValue);
        Assert.Equal("gom cả dạng ••••••••••", phone.OtherSpellingsText);
        Assert.Equal("•••• ", phone.Occurrences[0].BeforeText[..5]);
        Assert.Equal("•••• ••• •••", phone.Occurrences[0].ValueText);
        Assert.Equal("•••• ••• •••", phone.Occurrences[0].ContextPieces[1].Text);
        Assert.Equal("0912 345 678", phone.RawValue);

        review.ToggleHideValuesCommand.Execute(null);

        Assert.False(review.AreValuesHidden);
        Assert.Equal("0912 345 678", phone.DisplayValue);
        Assert.Equal("SĐT: ", phone.Occurrences[0].BeforeText);
    }

    [Fact]
    public async Task Override_Chosen_IsKeptAndNamedInTheRequestAsync()
    {
        ReviewViewModel review = await LoadAsync();
        ValueGroupViewModel email = review.FilteredGroups[1];
        review.SelectedGroup = email;
        Assert.Equal("Mã giả nhất quán", email.RuleMethodText);
        Assert.Null(email.OverrideChoice.Method);

        review.SetOverrideCommand.Execute(OverrideChoice.For(RedactionMethod.MaskAll));
        await _harness!.IdleAsync();

        Assert.True(email.HasOverride);
        Assert.Equal(RedactionMethod.MaskAll, email.OverrideChoice.Method);
        Assert.Equal(RedactionMethod.MaskAll, email.EffectiveMethod);
        Assert.Equal("**@*******.***", email.PreviewText);

        Veil.Core.Pipeline.ExportRequest request = review.BuildExportRequest(Options(), [], []);
        KeyValuePair<Veil.Core.Pipeline.ValueGroupKey, RedactionOptions> entry = Assert.Single(request.Overrides!);
        Assert.Equal(FindingKind.Email, entry.Key.Kind);
        Assert.Equal(RedactionMethod.MaskAll, entry.Value.Method);

        email.OverrideChoice = OverrideChoice.For(null);
        await _harness.IdleAsync();

        Assert.False(email.HasOverride);
        Assert.Equal("[EMAIL_001]", email.PreviewText);
        Assert.Null(review.BuildExportRequest(Options(), [], []).Overrides);
    }

    [Fact]
    public async Task Override_Remove_ShowsThatTheValueIsRemovedAsync()
    {
        ReviewViewModel review = await LoadAsync();

        review.FilteredGroups[1].OverrideChoice = OverrideChoice.For(RedactionMethod.Remove);
        await _harness!.IdleAsync();

        Assert.Equal("(xóa)", review.FilteredGroups[1].PreviewText);
    }

    [Fact]
    public async Task Override_Fake_ShowsAnExampleWithATooltipAsync()
    {
        ReviewViewModel review = await LoadAsync();
        ValueGroupViewModel phone = review.FilteredGroups[0];

        phone.OverrideChoice = OverrideChoice.For(RedactionMethod.Fake);
        await _harness!.IdleAsync();

        Assert.True(phone.IsExamplePreview);
        Assert.NotEqual(string.Empty, phone.PreviewText);
        Assert.NotEqual("0912 345 678", phone.PreviewText);
        Assert.Equal("Dữ liệu giả chỉ là ví dụ, được tạo mới mỗi lần xuất", phone.PreviewToolTip);
        Assert.False(review.FilteredGroups[1].IsExamplePreview);
    }

    [Fact]
    public async Task OverrideChoices_ListTheRuleAndTheSixMethodsAsync()
    {
        ReviewViewModel review = await LoadAsync();

        Assert.Equal(
            ["Theo bộ quy tắc", "Xóa", "Che toàn bộ", "Che một phần", "Thay bằng nhãn", "Mã giả nhất quán", "Dữ liệu giả"],
            review.OverrideChoices.Select(choice => choice.Text));
    }

    private static Veil.Core.Pipeline.ExportOptions Options() =>
        Veil.Core.Pipeline.ExportOptions.FromSettings(Veil.Core.Profiles.AppSettings.Default, 1);
}

internal static class ObservableCollectionHelper
{
    public static void AssertTexts(IEnumerable<string> actual, params string[] expected) => Assert.Equal(expected, actual);
}
