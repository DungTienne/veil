using Veil.App.ViewModels.Review;
using Veil.Core.Profiles;
using Xunit;
using static Veil.App.Tests.ViewModels.Review.ReviewTestData;

namespace Veil.App.Tests.ViewModels.Review;

/// <summary>Hiding values: the setting is the default of the review, the eye button is for this review only.</summary>
public sealed class ReviewViewModelHideValuesTests : IDisposable
{
    private ReviewHarness? _harness;

    public void Dispose() => _harness?.Dispose();

    private async Task<ReviewViewModel> LoadAsync(bool hideValues)
    {
        _harness = await ReviewHarness.LoadedAsync(SampleFiles(), settings: AppSettings.Default with { HideValuesInReview = hideValues });
        return _harness.ViewModel;
    }

    [Fact]
    public async Task Load_SettingHidesValues_StartsHiddenAsync()
    {
        ReviewViewModel review = await LoadAsync(hideValues: true);

        Assert.True(review.AreValuesHidden);
        Assert.All(review.FilteredGroups, group => Assert.NotEqual(group.RawValue, group.DisplayValue));
    }

    [Fact]
    public async Task Load_SettingShowsValues_StartsShownAsync()
    {
        ReviewViewModel review = await LoadAsync(hideValues: false);

        Assert.False(review.AreValuesHidden);
        Assert.All(review.FilteredGroups, group => Assert.Equal(group.RawValue, group.DisplayValue));
    }

    [Fact]
    public async Task SettingChanged_WhileOpen_AppliesAtOnceAsync()
    {
        ReviewViewModel review = await LoadAsync(hideValues: false);

        Assert.True(await _harness!.SettingsService.UpdateAsync(settings => settings with { HideValuesInReview = true }, TestContext.Current.CancellationToken));

        Assert.True(review.AreValuesHidden);
        Assert.All(review.FilteredGroups, group => Assert.NotEqual(group.RawValue, group.DisplayValue));

        Assert.True(await _harness.SettingsService.UpdateAsync(settings => settings with { HideValuesInReview = false }, TestContext.Current.CancellationToken));

        Assert.False(review.AreValuesHidden);
        Assert.All(review.FilteredGroups, group => Assert.Equal(group.RawValue, group.DisplayValue));
    }

    [Fact]
    public async Task OtherSettingChanged_KeepsTheEyeButtonAsTheUserSetItAsync()
    {
        ReviewViewModel review = await LoadAsync(hideValues: false);
        review.ToggleHideValuesCommand.Execute(null);

        Assert.True(await _harness!.SettingsService.UpdateAsync(settings => settings with { FileNameSuffix = "_moi" }, TestContext.Current.CancellationToken));

        Assert.True(review.AreValuesHidden);
    }

    [Fact]
    public async Task EyeButton_ChangesTheReviewOnly_AndDoesNotSaveAsync()
    {
        ReviewViewModel review = await LoadAsync(hideValues: false);

        review.ToggleHideValuesCommand.Execute(null);

        Assert.True(review.AreValuesHidden);
        Assert.False(_harness!.SettingsService.Current.HideValuesInReview);
        Assert.False((await _harness.Settings.LoadAsync(TestContext.Current.CancellationToken)).HideValuesInReview);
    }

    [Fact]
    public async Task Dispose_StopsListeningToTheSettingsAsync()
    {
        ReviewViewModel review = await LoadAsync(hideValues: false);
        review.Dispose();

        Assert.True(await _harness!.SettingsService.UpdateAsync(settings => settings with { HideValuesInReview = true }, TestContext.Current.CancellationToken));

        Assert.False(review.AreValuesHidden);
    }
}
