using Veil.App.ViewModels.Review;
using Veil.Core.Model;
using Veil.Core.Profiles;
using Xunit;
using static Veil.App.Tests.ViewModels.Review.ReviewTestData;

namespace Veil.App.Tests.ViewModels.Review;

/// <summary>The tiles and filters for the finance and "other" categories, and the search by digits for every number kind.</summary>
public sealed class ReviewViewModelCategoryTests : IDisposable
{
    private ReviewHarness? _harness;

    public void Dispose() => _harness?.Dispose();

    private static string RuleId(FindingKind kind) =>
        DefaultProfile.Create("x").Rules.OfType<BuiltInRule>().Single(rule => rule.Kind == kind).Id;

    private static Finding Found(FindingKind kind, string value, string cell, Confidence confidence = Confidence.High) =>
        Cell("c.xlsx", "Sheet1", cell, kind, value, confidence, RuleId(kind));

    private async Task<ReviewViewModel> LoadAsync()
    {
        _harness = await ReviewHarness.LoadedAsync(
        [
            File(
                "c.xlsx",
                [
                    Found(FindingKind.Phone, "0912 345 678", "A1"),
                    Found(FindingKind.CitizenId, "001095012345", "A2"),
                    Found(FindingKind.TaxCode, "0100109106", "A3"),
                    Found(FindingKind.BankAccount, "0123 4567 8901", "B1"),
                    Found(FindingKind.PaymentCard, "4111 1111 1111 1111", "B2"),
                    Found(FindingKind.DateOfBirth, "05/03/1990", "C1"),
                    Found(FindingKind.IpAddress, "192.168.1.10", "C2", Confidence.Medium),
                    Found(FindingKind.Secret, "ghp_abcdefghijklmnopqrstuvwxyz0123456789", "C3"),
                    Cell("c.xlsx", "Sheet1", "D1", FindingKind.Custom, "Minh Phát", evidence: FindingEvidence.CustomRule),
                ],
                sheets: ["Sheet1"]),
        ]);
        return _harness.ViewModel;
    }

    private static string[] Values(ReviewViewModel review) => [.. review.FilteredGroups.Select(group => group.RawValue)];

    [Fact]
    public async Task Tiles_CountEachCategoryAsync()
    {
        ReviewViewModel review = await LoadAsync();

        Assert.Equal(
            [("Tất cả giá trị", 9), ("SĐT", 1), ("Email", 0), ("Giấy tờ", 2), ("Tài chính", 2), ("Khác", 3), ("Quy tắc riêng", 1), ("Tin cậy trung bình", 1)],
            review.Tiles.Select(tile => (tile.Label, tile.Count)));
        Assert.Equal(
            [ReviewTileKind.All, ReviewTileKind.Phone, ReviewTileKind.Email, ReviewTileKind.Id, ReviewTileKind.Finance, ReviewTileKind.Other, ReviewTileKind.Custom, ReviewTileKind.MediumConfidence],
            review.Tiles.Select(tile => tile.Kind));
        Assert.Equal(["document_search", "phone", "mail", "contact_card", "building_bank", "more_horizontal", "tag", "warning"], review.Tiles.Select(tile => tile.IconName));
    }

    [Fact]
    public async Task SelectTile_Finance_ShowsAccountsAndCardsAsync()
    {
        ReviewViewModel review = await LoadAsync();

        review.SelectTileCommand.Execute(review.Tiles[4]);

        Assert.Equal(["0123 4567 8901", "4111 1111 1111 1111"], Values(review));
        Assert.All(review.FilteredGroups, group => Assert.True(group.KindChip.IsFinance));
    }

    [Fact]
    public async Task SelectTile_Other_ShowsBirthDatesNetworkAddressesAndSecretsAsync()
    {
        ReviewViewModel review = await LoadAsync();

        review.SelectTileCommand.Execute(review.Tiles[5]);

        Assert.Equal(["05/03/1990", "192.168.1.10", "ghp_abcdefghijklmnopqrstuvwxyz0123456789"], Values(review));
        Assert.All(review.FilteredGroups, group => Assert.True(group.KindChip.IsOther));
    }

    [Fact]
    public async Task SelectTile_Id_NowIncludesTheOtherIdentityDocumentsAsync()
    {
        ReviewViewModel review = await LoadAsync();

        review.SelectTileCommand.Execute(review.Tiles[3]);

        Assert.Equal(["001095012345", "0100109106"], Values(review));
    }

    [Fact]
    public async Task SelectTile_Custom_DoesNotIncludeBuiltInKindsAsync()
    {
        ReviewViewModel review = await LoadAsync();

        review.SelectTileCommand.Execute(review.Tiles[6]);

        Assert.Equal(["Minh Phát"], Values(review));
    }

    [Theory]
    [InlineData("0123456789 01", new[] { "0123 4567 8901" })]
    [InlineData("01234567-8901", new[] { "0123 4567 8901" })]
    [InlineData("4111111111111111", new[] { "4111 1111 1111 1111" })]
    [InlineData("4111 1111", new[] { "4111 1111 1111 1111" })]
    [InlineData("0100109106", new[] { "0100109106" })]
    [InlineData("0100-109-106", new[] { "0100109106" })]
    [InlineData("095012345", new[] { "001095012345" })]
    [InlineData("84912", new string[0])]
    public async Task Search_DigitsFindEveryNumberKindInAnySpellingAsync(string query, string[] expected)
    {
        ReviewViewModel review = await LoadAsync();

        review.SearchText = query;

        Assert.Equal(expected, Values(review));
    }

    [Fact]
    public async Task Search_TextStillFindsTheKindsThatAreNotNumbersAsync()
    {
        ReviewViewModel review = await LoadAsync();

        review.SearchText = "192.168";

        Assert.Equal(["192.168.1.10"], Values(review));
    }

    [Fact]
    public async Task Search_CountryCodeStillFindsAPhoneNumberAsync()
    {
        ReviewViewModel review = await LoadAsync();

        review.SearchText = "+84 912 345 678";

        Assert.Equal(["0912 345 678"], Values(review));
    }
}
