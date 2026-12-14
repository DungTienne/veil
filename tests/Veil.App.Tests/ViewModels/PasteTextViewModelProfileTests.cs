using Veil.App.Services;
using Veil.App.ViewModels;
using Veil.Core.Model;
using Veil.Core.Profiles;
using Xunit;

namespace Veil.App.Tests.ViewModels;

/// <summary>The paste text page follows the profile in use: the list, the choice, and cleaning again when the rules change.</summary>
public sealed class PasteTextViewModelProfileTests
{
    private const string Phone = "0912 345 678";

    private static Profile Default() => DefaultProfile.Create("Test");

    private static Profile Other() =>
        DefaultProfile.Create("Khác") with { Allowlist = [new AllowlistEntry(Phone)] };

    [Fact]
    public void New_ShowsTheProfileInUseAndTheNamesToChooseFrom()
    {
        var profiles = new FakeActiveProfileService(Default(), Other());

        PasteTextViewModel viewModel = PasteTextTestData.CreateViewModel(profiles: profiles);

        Assert.Equal("Test", viewModel.ProfileName);
        Assert.Equal("Test", viewModel.SelectedProfileName);
        Assert.Equal(["Khác", "Test"], viewModel.Profiles);
        Assert.False(string.IsNullOrEmpty(viewModel.ProfileSummary));
    }

    [Fact]
    public async Task Edited_CleansTheCurrentTextAgainAtOnceAndKeepsThePseudonymsAsync()
    {
        var profiles = new FakeActiveProfileService(Default());
        PasteTextViewModel viewModel = PasteTextTestData.CreateViewModel(profiles: profiles, debounce: TimeSpan.FromHours(1));
        viewModel.InputText = "Gọi " + Phone + " nhé";
        await viewModel.CleanNowCommand.ExecuteAsync(null);
        Assert.Equal(["[SĐT_001]"], viewModel.Replacements());

        // The number goes on the allowlist: the very next result leaves it alone, without waiting for the debounce.
        profiles.Raise(Default() with { Allowlist = [new AllowlistEntry(Phone)] }, ProfileChangeReason.Edited);
        await viewModel.WhenCleanedAsync();

        Assert.Empty(viewModel.Replacements());
        Assert.Equal("Gọi " + Phone + " nhé", string.Concat(viewModel.OutputPieces.Select(piece => piece.Text)));
        Assert.NotNull(viewModel.AllowlistNote);

        profiles.Raise(Default(), ProfileChangeReason.Edited);
        await viewModel.WhenCleanedAsync();

        Assert.Equal(["[SĐT_001]"], viewModel.Replacements());
    }

    [Fact]
    public async Task Edited_ChipsUseTheNamesOfTheNewRulesAsync()
    {
        var profiles = new FakeActiveProfileService(Default());
        PasteTextViewModel viewModel = PasteTextTestData.CreateViewModel(profiles: profiles);
        await viewModel.TypeAsync("Khách Minh Phát gọi");
        Assert.Empty(viewModel.KindChips);

        profiles.Raise(
            Default() with { Rules = [.. Default().Rules, PasteTextTestData.KeywordPseudonymRule("c1", "Tên KH", "Minh Phát")] },
            ProfileChangeReason.Edited);
        await viewModel.WhenCleanedAsync();

        Assert.Equal(["1 Tên KH"], viewModel.KindChips.Select(chip => chip.Text));
    }

    [Fact]
    public async Task Selected_ShowsTheNewProfileAndCleansWithItAsync()
    {
        var profiles = new FakeActiveProfileService(Default(), Other());
        PasteTextViewModel viewModel = PasteTextTestData.CreateViewModel(profiles: profiles);
        await viewModel.TypeAsync("Gọi " + Phone);
        Assert.Single(viewModel.Replacements());

        profiles.Raise(Other(), ProfileChangeReason.Selected);
        await viewModel.WhenCleanedAsync();

        Assert.Equal("Khác", viewModel.ProfileName);
        Assert.Equal("Khác", viewModel.SelectedProfileName);
        Assert.Empty(viewModel.Replacements());
    }

    [Fact]
    public async Task ChoosingAProfileInTheList_SelectsItInTheServiceAndCleansAgainAsync()
    {
        var profiles = new FakeActiveProfileService(Default(), Other());
        PasteTextViewModel viewModel = PasteTextTestData.CreateViewModel(profiles: profiles);
        await viewModel.TypeAsync("Gọi " + Phone);

        viewModel.SelectedProfileName = "Khác";
        await viewModel.WhenProfileChangedAsync();
        await viewModel.WhenCleanedAsync();

        Assert.Equal(["Khác"], profiles.Selected);
        Assert.Equal("Khác", viewModel.ProfileName);
        Assert.Empty(viewModel.Replacements());
    }

    [Fact]
    public async Task ChoosingAProfileInTheList_Fails_PutsTheOldChoiceBackAsync()
    {
        var profiles = new FakeActiveProfileService(Default(), Other()) { SelectError = ProfileErrorCode.NotFound };
        PasteTextViewModel viewModel = PasteTextTestData.CreateViewModel(profiles: profiles);

        viewModel.SelectedProfileName = "Khác";
        await viewModel.WhenProfileChangedAsync();

        Assert.Equal("Test", viewModel.SelectedProfileName);
        Assert.Equal("Test", viewModel.ProfileName);
    }

    [Fact]
    public void ChoosingTheProfileInUse_AsksNothing()
    {
        var profiles = new FakeActiveProfileService(Default(), Other());
        PasteTextViewModel viewModel = PasteTextTestData.CreateViewModel(profiles: profiles);

        viewModel.SelectedProfileName = "test";

        Assert.Empty(profiles.Selected);
    }

    [Fact]
    public void NamesChanged_RefreshesTheListAndKeepsTheSelection()
    {
        var profiles = new FakeActiveProfileService(Default());
        PasteTextViewModel viewModel = PasteTextTestData.CreateViewModel(profiles: profiles);

        profiles.Raise(Other(), ProfileChangeReason.Selected);
        profiles.Raise(Default(), ProfileChangeReason.Selected);
        profiles.RaiseNamesChanged();

        Assert.Equal(["Khác", "Test"], viewModel.Profiles);
        Assert.Equal("Test", viewModel.SelectedProfileName);
    }

    [Fact]
    public async Task Edited_NoTextYet_AppliesTheNewProfileToTheNextTextAsync()
    {
        var profiles = new FakeActiveProfileService(Default());
        PasteTextViewModel viewModel = PasteTextTestData.CreateViewModel(profiles: profiles);

        profiles.Raise(Other(), ProfileChangeReason.Selected);
        await viewModel.TypeAsync("Gọi " + Phone);

        Assert.Empty(viewModel.Replacements());
        Assert.NotNull(viewModel.AllowlistNote);
    }

    [Fact]
    public async Task Dispose_StopsListeningToTheProfileInUseAsync()
    {
        var profiles = new FakeActiveProfileService(Default(), Other());
        PasteTextViewModel viewModel = PasteTextTestData.CreateViewModel(profiles: profiles);
        viewModel.Dispose();

        profiles.Raise(Other(), ProfileChangeReason.Selected);
        await viewModel.WhenCleanedAsync();

        Assert.Equal("Test", viewModel.ProfileName);
    }
}
