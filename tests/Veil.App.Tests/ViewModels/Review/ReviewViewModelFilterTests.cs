using Veil.App.ViewModels.Review;
using Xunit;
using static Veil.App.Tests.ViewModels.Review.ReviewTestData;

namespace Veil.App.Tests.ViewModels.Review;

/// <summary>The filters of the table: tile, file, sheet, confidence, search (also with its delay).</summary>
public sealed class ReviewViewModelFilterTests : IDisposable
{
    private ReviewHarness? _harness;

    public void Dispose() => _harness?.Dispose();

    private async Task<ReviewViewModel> LoadAsync(TimeSpan? debounce = null, TimeProvider? time = null)
    {
        _harness = await ReviewHarness.LoadedAsync(SampleFiles(), debounce: debounce, time: time);
        return _harness.ViewModel;
    }

    private static string[] Values(ReviewViewModel review) => [.. review.FilteredGroups.Select(group => group.RawValue)];

    [Fact]
    public async Task SelectTile_FiltersByKindAndASecondClickGoesBackToAllAsync()
    {
        ReviewViewModel review = await LoadAsync();
        ReviewTileViewModel phone = review.Tiles[1];

        review.SelectTileCommand.Execute(phone);

        Assert.Equal(["0912 345 678", "0987654321"], Values(review));
        Assert.True(phone.IsActive);
        Assert.False(review.Tiles[0].IsActive);
        Assert.Equal(ReviewTileKind.Phone, review.ActiveTileKind);

        review.SelectTileCommand.Execute(phone);

        Assert.Equal(6, review.FilteredGroups.Count);
        Assert.True(review.Tiles[0].IsActive);
    }

    [Theory]
    [InlineData(3, new[] { "001095012345", "025631478" })]
    [InlineData(4, new string[0])]
    [InlineData(5, new string[0])]
    [InlineData(6, new[] { "Minh Phát" })]
    [InlineData(7, new[] { "025631478", "0987654321" })]
    public async Task SelectTile_IdFinanceOtherCustomAndMedium_FilterTheirValuesAsync(int tileIndex, string[] expected)
    {
        ReviewViewModel review = await LoadAsync();

        review.SelectTileCommand.Execute(review.Tiles[tileIndex]);

        Assert.Equal(expected, Values(review));
    }

    [Fact]
    public async Task SelectedFile_NarrowsTheRowsButNotTheDecisionsAsync()
    {
        ReviewViewModel review = await LoadAsync();

        review.SelectedFile = review.Files[2];

        Assert.Equal(["0912 345 678", "ha@example.com", "0987654321"], Values(review));
        Assert.False(review.HasSheetFilter);

        review.FilteredGroups[0].IsChecked = false;
        review.SelectedFile = review.Files[0];

        Assert.Equal(6, review.FilteredGroups.Count);
        Assert.Equal(ValueGroupState.Skip, review.FilteredGroups[0].State);
        Assert.Equal(0, review.FilteredGroups[0].SelectedCount);
    }

    [Fact]
    public async Task SelectedFile_ARowKnowsHowManyFilesItIsInAsync()
    {
        ReviewViewModel review = await LoadAsync();

        review.SelectedFile = review.Files[1];

        Assert.Equal(["0912 345 678", "ha@example.com", "001095012345", "025631478", "Minh Phát"], Values(review));
    }

    [Fact]
    public async Task SheetFilter_OneWorkbook_NarrowsToTheSheetAsync()
    {
        ReviewViewModel review = await LoadAsync();

        review.SelectedFile = review.Files[1];

        Assert.True(review.HasSheetFilter);
        Assert.Equal(["Mọi sheet", "KH_HaNoi", "KH_HCM"], review.SheetChoices.Select(choice => choice.Text));
        Assert.Null(review.SelectedSheetChoice!.Name);

        review.SelectedSheetChoice = review.SheetChoices[2];

        Assert.Equal(["0912 345 678", "025631478", "Minh Phát"], Values(review));

        review.SelectedFile = review.Files[0];

        Assert.False(review.HasSheetFilter);
        Assert.Empty(review.SheetChoices);
        Assert.Equal(6, review.FilteredGroups.Count);
    }

    [Fact]
    public async Task ConfidenceFilter_HighAndMedium_NarrowTheRowsAsync()
    {
        ReviewViewModel review = await LoadAsync();

        review.SelectedConfidence = review.ConfidenceChoices[2];
        Assert.Equal(["025631478", "0987654321"], Values(review));

        review.SelectedConfidence = review.ConfidenceChoices[1];
        Assert.Equal(["0912 345 678", "ha@example.com", "001095012345", "Minh Phát"], Values(review));

        review.SelectedConfidence = review.ConfidenceChoices[0];
        Assert.Equal(6, review.FilteredGroups.Count);
        Assert.Equal(["Mọi độ tin cậy", "Cao", "Trung bình"], review.ConfidenceChoices.Select(choice => choice.Text));
    }

    [Fact]
    public async Task Filters_AreCombinedAsync()
    {
        ReviewViewModel review = await LoadAsync();

        review.SelectTileCommand.Execute(review.Tiles[1]);
        review.SelectedConfidence = review.ConfidenceChoices[2];
        review.SelectedFile = review.Files[2];

        Assert.Equal(["0987654321"], Values(review));
    }

    [Theory]
    [InlineData("0912345678", new[] { "0912 345 678" })]
    [InlineData("0912 345 678", new[] { "0912 345 678" })]
    [InlineData("+84 912 345 678", new[] { "0912 345 678" })]
    [InlineData("912345", new[] { "0912 345 678" })]
    [InlineData("0987", new[] { "0987654321" })]
    [InlineData("HA@EXAMPLE", new[] { "ha@example.com" })]
    [InlineData("minh", new[] { "Minh Phát" })]
    [InlineData("Phát", new[] { "Minh Phát" })]
    [InlineData("khong co", new string[0])]
    public async Task Search_FindsASpellingWithoutRegardToCaseOrSeparatorsAsync(string text, string[] expected)
    {
        ReviewViewModel review = await LoadAsync();

        review.SearchText = text;

        Assert.Equal(expected, Values(review));
    }

    [Fact]
    public async Task Search_AnotherSpellingOfTheValue_FindsTheGroupAsync()
    {
        ReviewViewModel review = await LoadAsync();

        // "0912345678" is only an other spelling of the group that is shown as "0912 345 678".
        review.SearchText = "0912345678";

        Assert.Equal("0912 345 678", Assert.Single(review.FilteredGroups).RawValue);
    }

    [Fact]
    public async Task Search_ClearSearch_ShowsEverythingAgainAsync()
    {
        ReviewViewModel review = await LoadAsync();
        review.SearchText = "minh";

        review.ClearSearchCommand.Execute(null);

        Assert.Equal(string.Empty, review.SearchText);
        Assert.Equal(6, review.FilteredGroups.Count);
    }

    [Fact]
    public async Task Search_WaitsForTheDelayAndRestartsItOnEveryChangeAsync()
    {
        var clock = new ManualTimeProvider();
        ReviewViewModel review = await LoadAsync(TimeSpan.FromMilliseconds(300), clock);

        review.SearchText = "minh";
        clock.Advance(TimeSpan.FromMilliseconds(299));
        Assert.Equal(6, review.FilteredGroups.Count);

        review.SearchText = "minh ";
        clock.Advance(TimeSpan.FromMilliseconds(200));
        Assert.Equal(6, review.FilteredGroups.Count);

        clock.Advance(TimeSpan.FromMilliseconds(100));
        await _harness!.IdleAsync();

        Assert.Equal(["Minh Phát"], Values(review));
    }

    [Fact]
    public async Task Rows_ThatLeaveTheTable_AreNoLongerSelectedAsync()
    {
        ReviewViewModel review = await LoadAsync();
        review.SelectedGroups.Add(review.FilteredGroups[0]);
        review.SelectedGroups.Add(review.FilteredGroups[4]);
        review.SelectedGroup = review.FilteredGroups[4];

        review.SelectTileCommand.Execute(review.Tiles[1]);

        Assert.Equal(["0912 345 678"], review.SelectedGroups.Select(group => group.RawValue));
        Assert.Null(review.SelectedGroup);
    }
}
