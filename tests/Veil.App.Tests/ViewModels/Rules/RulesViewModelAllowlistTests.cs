using Veil.App.Resources;
using Veil.App.ViewModels;
using Veil.App.ViewModels.Rules;
using Veil.Core.Model;
using Veil.Core.Profiles;
using Xunit;

namespace Veil.App.Tests.ViewModels.Rules;

public sealed class RulesViewModelAllowlistTests
{
    private static RulesHarness WithEntries(params AllowlistEntry[] entries) =>
        new(DefaultProfile.Create(Strings.Profile_Default_Name) with { Allowlist = entries });

    [Fact]
    public async Task Add_TrimsSavesAndClearsTheBoxesAsync()
    {
        var harness = new RulesHarness();
        harness.ViewModel.NewAllowlistValue = "  1900 6868 ";
        harness.ViewModel.NewAllowlistNote = " hotline công ty ";

        await harness.ViewModel.AddAllowlistCommand.ExecuteAsync(null);

        Assert.Equal([new AllowlistEntry("1900 6868", "hotline công ty")], harness.Stored.Allowlist);
        Assert.Equal(["1900 6868"], harness.ViewModel.AllowlistEntries.Select(entry => entry.Value));
        Assert.True(harness.ViewModel.AllowlistEntries[0].HasNote);
        Assert.True(harness.ViewModel.HasAllowlistEntries);
        Assert.Equal(string.Empty, harness.ViewModel.NewAllowlistValue);
        Assert.Equal(string.Empty, harness.ViewModel.NewAllowlistNote);
        Assert.False(harness.ViewModel.HasAllowlistError);
    }

    [Fact]
    public async Task Add_WithoutANote_StoresNullAsync()
    {
        var harness = new RulesHarness();
        harness.ViewModel.NewAllowlistValue = "cskh@veil-demo.vn";
        harness.ViewModel.NewAllowlistNote = "   ";

        await harness.ViewModel.AddAllowlistCommand.ExecuteAsync(null);

        Assert.Equal([new AllowlistEntry("cskh@veil-demo.vn", null)], harness.Stored.Allowlist);
        Assert.False(harness.ViewModel.AllowlistEntries[0].HasNote);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public async Task Add_Blank_IsIgnoredAsync(string text)
    {
        var harness = new RulesHarness();
        harness.ViewModel.NewAllowlistValue = text;

        await harness.ViewModel.AddAllowlistCommand.ExecuteAsync(null);

        Assert.Equal(0, harness.Profiles.UpdateCount);
        Assert.False(harness.ViewModel.HasAllowlistError);
    }

    [Theory]
    [InlineData("19006868")]
    [InlineData("1900.6868")]
    [InlineData("  1900 6868  ")]
    public async Task Add_SameNumberAsAnExistingValue_IsRefusedInlineAsync(string text)
    {
        RulesHarness harness = WithEntries(new AllowlistEntry("1900 6868", "hotline"));
        harness.ViewModel.NewAllowlistValue = text;
        harness.ViewModel.NewAllowlistNote = "ghi chú";

        await harness.ViewModel.AddAllowlistCommand.ExecuteAsync(null);

        Assert.True(harness.ViewModel.HasAllowlistError);
        Assert.Contains("đã có trong danh sách", harness.ViewModel.AllowlistError, StringComparison.Ordinal);
        Assert.Contains(text.Trim(), harness.ViewModel.AllowlistError, StringComparison.Ordinal);
        Assert.Equal(0, harness.Profiles.UpdateCount);
        Assert.Single(harness.Stored.Allowlist);
        Assert.Equal(text, harness.ViewModel.NewAllowlistValue);
    }

    [Fact]
    public async Task Add_TextAlreadyThereIgnoringCase_IsRefusedAsync()
    {
        RulesHarness harness = WithEntries(new AllowlistEntry("CSKH@veil-demo.vn"));
        harness.ViewModel.NewAllowlistValue = "cskh@veil-demo.vn";

        await harness.ViewModel.AddAllowlistCommand.ExecuteAsync(null);

        Assert.True(harness.ViewModel.HasAllowlistError);
    }

    [Fact]
    public async Task TypingAgain_ClearsTheInlineMessageAsync()
    {
        RulesHarness harness = WithEntries(new AllowlistEntry("1900 6868"));
        harness.ViewModel.NewAllowlistValue = "19006868";
        await harness.ViewModel.AddAllowlistCommand.ExecuteAsync(null);

        harness.ViewModel.NewAllowlistValue = "1900686";

        Assert.False(harness.ViewModel.HasAllowlistError);
        Assert.Null(harness.ViewModel.AllowlistError);
    }

    [Fact]
    public async Task Add_SaveFails_KeepsTheTextAndShowsErrorAsync()
    {
        var harness = new RulesHarness();
        harness.Profiles.UpdateError = ProfileErrorCode.WriteFailed;
        harness.ViewModel.NewAllowlistValue = "1900 6868";

        await harness.ViewModel.AddAllowlistCommand.ExecuteAsync(null);

        Assert.Equal("1900 6868", harness.ViewModel.NewAllowlistValue);
        Assert.Empty(harness.ViewModel.AllowlistEntries);
        Assert.Equal(RulesNoticeKind.Error, harness.ViewModel.NoticeKind);
    }

    [Fact]
    public async Task Remove_DeletesAtOnce_AndOffersUndoAsync()
    {
        RulesHarness harness = WithEntries(new AllowlistEntry("a"), new AllowlistEntry("b", "ghi chú"), new AllowlistEntry("c"));

        await harness.ViewModel.AllowlistEntries[1].RemoveCommand.ExecuteAsync(null);

        Assert.Equal(["a", "c"], harness.Stored.Allowlist.Select(entry => entry.Value));
        Assert.Equal(["a", "c"], harness.ViewModel.AllowlistEntries.Select(entry => entry.Value));
        Assert.Equal(RulesNoticeKind.AllowlistRemoved, harness.ViewModel.NoticeKind);
        Assert.Contains("b", harness.ViewModel.NoticeText, StringComparison.Ordinal);
        Assert.True(harness.ViewModel.CanUndoNotice);
    }

    [Fact]
    public async Task Undo_PutsTheValueBackWithItsNoteAtTheSamePlaceAsync()
    {
        RulesHarness harness = WithEntries(new AllowlistEntry("a"), new AllowlistEntry("b", "ghi chú"), new AllowlistEntry("c"));

        await harness.ViewModel.AllowlistEntries[1].RemoveCommand.ExecuteAsync(null);
        await harness.ViewModel.UndoNoticeCommand.ExecuteAsync(null);

        Assert.Equal(
            [new AllowlistEntry("a"), new AllowlistEntry("b", "ghi chú"), new AllowlistEntry("c")],
            harness.Stored.Allowlist);
        Assert.Equal(["a", "b", "c"], harness.ViewModel.AllowlistEntries.Select(entry => entry.Value));
        Assert.False(harness.ViewModel.HasNotice);
    }

    [Fact]
    public async Task Remove_SaveFails_KeepsTheValueAndShowsErrorAsync()
    {
        RulesHarness harness = WithEntries(new AllowlistEntry("a"));
        harness.Profiles.UpdateError = ProfileErrorCode.WriteFailed;

        await harness.ViewModel.AllowlistEntries[0].RemoveCommand.ExecuteAsync(null);

        Assert.Single(harness.ViewModel.AllowlistEntries);
        Assert.Equal(RulesNoticeKind.Error, harness.ViewModel.NoticeKind);
        Assert.False(harness.ViewModel.CanUndoNotice);
    }
}
