using Veil.App.ViewModels;
using Veil.Core.Profiles;
using Xunit;

namespace Veil.App.Tests.ViewModels.CleanFiles;

/// <summary>The bar that says a profile of an older version got the new built-in kinds.</summary>
public sealed class CleanFilesViewModelUpgradeNoticeTests : IDisposable
{
    private readonly CleanFilesHarness _harness = new();

    private CleanFilesViewModel ViewModel => _harness.ViewModel;

    public void Dispose() => _harness.Dispose();

    [Fact]
    public async Task Start_ProfileFromVersion010_ShowsTheBarWithTheNameAndTheCountAsync()
    {
        await _harness.Profiles.SaveAsync(OldProfileData.Version010("Mặc định"), previousName: null, TestContext.Current.CancellationToken);

        await _harness.StartAsync();

        Assert.True(ViewModel.HasUpgradeNotice);
        Assert.Equal("Đã thêm 12 loại dữ liệu mới vào bộ quy tắc \"Mặc định\" (bật sẵn). Xem ở màn Quy tắc.", ViewModel.UpgradeNoticeText);
    }

    [Fact]
    public async Task Start_UpToDateProfile_ShowsNoBarAsync()
    {
        await _harness.StartAsync();

        Assert.False(ViewModel.HasUpgradeNotice);
        Assert.Null(ViewModel.UpgradeNoticeText);
    }

    [Fact]
    public async Task Dismiss_HidesTheBarForGoodAsync()
    {
        await _harness.Profiles.SaveAsync(OldProfileData.Version010("Mặc định"), previousName: null, TestContext.Current.CancellationToken);
        await _harness.StartAsync();

        ViewModel.DismissUpgradeNoticeCommand.Execute(null);

        Assert.False(ViewModel.HasUpgradeNotice);
        Assert.Null(_harness.ActiveProfile.PendingUpgrade);
    }

    [Fact]
    public async Task OpenRules_GoesToTheRulesPageAndHidesTheBarAsync()
    {
        await _harness.Profiles.SaveAsync(OldProfileData.Version010("Mặc định"), previousName: null, TestContext.Current.CancellationToken);
        await _harness.StartAsync();

        ViewModel.OpenUpgradedRulesCommand.Execute(null);

        Assert.Equal([NavKey.Rules], _harness.Navigation.Requests);
        Assert.False(ViewModel.HasUpgradeNotice);
    }

    [Fact]
    public async Task Select_SameProfileAfterDismiss_DoesNotShowTheBarAgainAsync()
    {
        await _harness.Profiles.SaveAsync(OldProfileData.Version010("Mặc định"), previousName: null, TestContext.Current.CancellationToken);
        await _harness.StartAsync();
        ViewModel.DismissUpgradeNoticeCommand.Execute(null);

        await _harness.ActiveProfile.SelectAsync("Mặc định", TestContext.Current.CancellationToken);

        Assert.False(ViewModel.HasUpgradeNotice);
    }
}
