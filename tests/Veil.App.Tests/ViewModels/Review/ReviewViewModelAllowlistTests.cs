using Veil.App.Services;
using Veil.App.ViewModels.Review;
using Veil.Core.Model;
using Veil.Core.Pipeline;
using Xunit;
using static Veil.App.Tests.ViewModels.Review.ReviewTestData;

namespace Veil.App.Tests.ViewModels.Review;

/// <summary>"Always skip": the allowlist of the profile is saved at once, the notice offers undo, a failed save changes nothing.</summary>
public sealed class ReviewViewModelAllowlistTests : IDisposable
{
    private ReviewHarness? _harness;

    public void Dispose() => _harness?.Dispose();

    private async Task<ReviewViewModel> LoadAsync(Profile? profile = null, bool brokenStore = false)
    {
        _harness = await ReviewHarness.LoadedAsync(SampleFiles(), profile, brokenStore: brokenStore);
        return _harness.ViewModel;
    }

    private async Task<Profile> SavedProfileAsync() =>
        (await _harness!.Store.LoadAsync("Test", TestContext.Current.CancellationToken)).Profile!;

    [Fact]
    public async Task AlwaysSkip_SavesTheValueInTheProfileAndMarksItAsAnExceptionAsync()
    {
        ReviewViewModel review = await LoadAsync();
        var changed = new List<Profile>();
        review.ProfileChanged += (_, profile) => changed.Add(profile);
        ValueGroupViewModel phone = review.FilteredGroups[0];
        review.SelectedGroup = phone;

        await review.AlwaysSkipCommand.ExecuteAsync(null);
        await _harness!.IdleAsync();

        Assert.Equal(ValueGroupState.Allowlisted, phone.State);
        Assert.True(phone.IsAllowlisted);
        Assert.Equal("Ngoại lệ", phone.PreviewText);
        Assert.False(phone.IsChecked);
        Assert.Equal((5, 1), (review.ProcessCount, review.SkipCount));
        Assert.Equal("0912 345 678", Assert.Single((await SavedProfileAsync()).Allowlist).Value);
        Assert.Equal("0912 345 678", Assert.Single(Assert.Single(changed).Allowlist).Value);
        Assert.Equal(ReviewNoticeKind.AllowlistAdded, review.NoticeKind);
        Assert.Equal("Đã thêm 1 giá trị vào danh sách ngoại lệ của bộ quy tắc \"Test\".", review.NoticeText);
        Assert.True(review.HasNotice);
        Assert.True(review.IsAllowlistNotice);
        Assert.False(review.IsErrorNotice);
    }

    [Fact]
    public async Task AlwaysSkip_AllowlistedValue_CannotBeChangedAndIsNotInTheRequestAsync()
    {
        ReviewViewModel review = await LoadAsync();
        ValueGroupViewModel phone = review.FilteredGroups[0];
        review.SelectedGroup = phone;
        await review.AlwaysSkipCommand.ExecuteAsync(null);

        phone.IsChecked = true;
        phone.Occurrences[0].IsChecked = true;
        phone.OverrideChoice = OverrideChoice.For(Veil.Core.Model.RedactionMethod.Remove);
        review.SelectedGroups.Add(phone);
        review.BulkProcessCommand.Execute(null);

        Assert.Equal(ValueGroupState.Allowlisted, phone.State);
        Assert.False(phone.Occurrences[0].IsEnabled);
        Assert.False(phone.HasOverride);
        ExportRequest request = review.BuildExportRequest(ExportOptions.FromSettings(Veil.Core.Profiles.AppSettings.Default, 1), [], []);
        Assert.DoesNotContain(request.Items.SelectMany(item => item.Approved), finding => finding.Value.Contains("0912", StringComparison.Ordinal));
        Assert.Single(request.Job.Profile.Allowlist);
    }

    [Fact]
    public async Task AlwaysSkip_Undo_RemovesTheEntryAndRestoresTheStatesAsync()
    {
        ReviewViewModel review = await LoadAsync();
        var changed = new List<Profile>();
        review.ProfileChanged += (_, profile) => changed.Add(profile);
        ValueGroupViewModel phone = review.FilteredGroups[0];
        review.SelectedGroup = phone;
        phone.Occurrences[1].IsChecked = false;
        await review.AlwaysSkipCommand.ExecuteAsync(null);

        await review.UndoNoticeCommand.ExecuteAsync(null);
        await _harness!.IdleAsync();

        Assert.Equal(ValueGroupState.Partial, phone.State);
        Assert.Equal(3, phone.SelectedCount);
        Assert.Empty((await SavedProfileAsync()).Allowlist);
        Assert.Equal(2, changed.Count);
        Assert.Empty(changed[1].Allowlist);
        Assert.False(review.HasNotice);
        Assert.Equal((6, 0), (review.ProcessCount, review.SkipCount));
    }

    [Fact]
    public async Task AlwaysSkip_SaveFails_ChangesNothingAndShowsAnErrorAsync()
    {
        ReviewViewModel review = await LoadAsync(brokenStore: true);
        var changed = new List<Profile>();
        review.ProfileChanged += (_, profile) => changed.Add(profile);
        ValueGroupViewModel phone = review.FilteredGroups[0];
        review.SelectedGroup = phone;

        await review.AlwaysSkipCommand.ExecuteAsync(null);

        Assert.Equal(ValueGroupState.Process, phone.State);
        Assert.Empty(review.Profile.Allowlist);
        Assert.Empty(changed);
        Assert.Equal(ReviewNoticeKind.Error, review.NoticeKind);
        Assert.True(review.IsErrorNotice);
        Assert.Equal("Không lưu được danh sách ngoại lệ. Các giá trị vẫn giữ trạng thái cũ.", review.NoticeText);
        Assert.Equal((6, 0), (review.ProcessCount, review.SkipCount));
    }

    [Fact]
    public async Task AlwaysSkip_GoesThroughTheActiveProfileAsAReviewEditAsync()
    {
        ReviewViewModel review = await LoadAsync();
        var changes = new List<ProfileChangedEventArgs>();
        _harness!.Service.CurrentChanged += (_, e) => changes.Add(e);
        review.SelectedGroup = review.FilteredGroups[0];

        await review.AlwaysSkipCommand.ExecuteAsync(null);

        ProfileChangedEventArgs change = Assert.Single(changes);
        Assert.Equal((ProfileChangeReason.Edited, ProfileChangeOrigin.Review), (change.Reason, change.Origin));
        Assert.Equal("0912 345 678", Assert.Single(change.Profile.Allowlist).Value);
        Assert.Same(change.Profile, _harness.Service.Current);

        await review.UndoNoticeCommand.ExecuteAsync(null);

        Assert.Equal(ProfileChangeOrigin.Review, changes[1].Origin);
        Assert.Empty(changes[1].Profile.Allowlist);
    }

    [Fact]
    public async Task AlwaysSkip_KeepsWhatTheRulesScreenChangedMeanwhileAsync()
    {
        ReviewViewModel review = await LoadAsync();
        await _harness!.Service.UpdateAsync(profile => profile with { Allowlist = [new AllowlistEntry("1900 6868")] }, TestContext.Current.CancellationToken);
        review.SelectedGroup = review.FilteredGroups[0];

        await review.AlwaysSkipCommand.ExecuteAsync(null);

        Assert.Equal(["1900 6868", "0912 345 678"], (await SavedProfileAsync()).Allowlist.Select(entry => entry.Value));

        await review.UndoNoticeCommand.ExecuteAsync(null);

        Assert.Equal(["1900 6868"], (await SavedProfileAsync()).Allowlist.Select(entry => entry.Value));
    }

    [Fact]
    public async Task AlwaysSkip_WhenAnotherProfileIsInUse_ChangesTheProfileOfTheReviewOnlyAsync()
    {
        ReviewViewModel review = await LoadAsync();
        await _harness!.Service.CreateAsync("Khác", TestContext.Current.CancellationToken);
        var changes = new List<ProfileChangedEventArgs>();
        _harness.Service.CurrentChanged += (_, e) => changes.Add(e);
        review.SelectedGroup = review.FilteredGroups[0];

        await review.AlwaysSkipCommand.ExecuteAsync(null);

        Assert.Empty(changes);
        Assert.Empty(_harness.Service.Current.Allowlist);
        Assert.Single((await SavedProfileAsync()).Allowlist);
    }
    [Fact]
    public async Task AlwaysSkip_BulkAndInfoBarDismissAsync()
    {
        ReviewViewModel review = await LoadAsync();
        review.SelectedGroups.Add(review.FilteredGroups[1]);
        review.SelectedGroups.Add(review.FilteredGroups[2]);

        await review.BulkAlwaysSkipCommand.ExecuteAsync(null);

        Assert.Equal(["ha@example.com", "001095012345"], (await SavedProfileAsync()).Allowlist.Select(entry => entry.Value));
        Assert.Equal([ValueGroupState.Process, ValueGroupState.Allowlisted, ValueGroupState.Allowlisted], review.FilteredGroups.Take(3).Select(group => group.State));
        Assert.Equal("Đã thêm 2 giá trị vào danh sách ngoại lệ của bộ quy tắc \"Test\".", review.NoticeText);

        review.DismissNoticeCommand.Execute(null);

        Assert.False(review.HasNotice);
    }

    [Fact]
    public async Task AlwaysSkip_ValueTheAllowlistCoversAlready_NeedsNoNewEntryAsync()
    {
        // The finding is from an older scan; the profile allowed the number meanwhile.
        ReviewViewModel review = await LoadAsync(ReviewTestData.Profile(new AllowlistEntry("0912345678")));
        var changed = new List<Profile>();
        review.ProfileChanged += (_, profile) => changed.Add(profile);

        review.SelectedGroup = review.FilteredGroups[0];
        await review.AlwaysSkipCommand.ExecuteAsync(null);

        Assert.Equal(ValueGroupState.Allowlisted, review.FilteredGroups[0].State);
        Assert.Single(review.Profile.Allowlist);
        Assert.Empty(changed);

        // Nothing was written: the stored profile is the one the harness saved, with its one entry.
        Assert.Equal("0912345678", Assert.Single((await SavedProfileAsync()).Allowlist).Value);
    }

    [Fact]
    public async Task AlwaysSkip_AlreadyOnTheAllowlist_DoesNothingAsync()
    {
        ReviewViewModel review = await LoadAsync();
        review.SelectedGroup = review.FilteredGroups[0];
        await review.AlwaysSkipCommand.ExecuteAsync(null);
        review.DismissNoticeCommand.Execute(null);

        await review.AlwaysSkipCommand.ExecuteAsync(null);

        Assert.Single((await SavedProfileAsync()).Allowlist);
        Assert.False(review.HasNotice);
    }

    [Fact]
    public async Task AlwaysSkip_WithoutASelectedValue_DoesNothingAsync()
    {
        ReviewViewModel review = await LoadAsync();

        await review.AlwaysSkipCommand.ExecuteAsync(null);

        Assert.False(review.HasNotice);
        Assert.Equal(0, review.SkipCount);
    }
}
