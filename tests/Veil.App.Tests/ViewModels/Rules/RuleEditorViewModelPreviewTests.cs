using Veil.App.Resources;
using Veil.App.ViewModels.Rules;
using Veil.Core.Model;
using Xunit;

namespace Veil.App.Tests.ViewModels.Rules;

public sealed class RuleEditorViewModelPreviewTests
{
    private static readonly TimeSpan _debounce = TimeSpan.FromMilliseconds(300);

    private static string[] Hits(RuleEditorViewModel editor) => [.. editor.PreviewPieces.Where(piece => piece.IsHit).Select(piece => piece.Text)];

    private static string Joined(RuleEditorViewModel editor) => string.Concat(editor.PreviewPieces.Select(piece => piece.Text));

    [Fact]
    public void New_StartsWithTheSampleOfTheKind_NothingMarkedYet()
    {
        RuleEditorViewModel editor = RuleEditorHarness.Add();

        Assert.Equal(Strings.Rules_Editor_Preview_Keyword_Text, editor.PreviewText);
        Assert.True(editor.IsPreviewAvailable);
        Assert.Equal(string.Empty, editor.TableRuleNote);
        Assert.Equal(editor.PreviewText, Joined(editor));
        Assert.Empty(Hits(editor));
    }

    [Fact]
    public async Task Keywords_AreMarkedAfterThePauseAsync()
    {
        var time = new ManualTimeProvider();
        RuleEditorViewModel editor = RuleEditorHarness.Add(time);
        editor.PreviewText = "Khách: Công ty Minh Phát và công ty Hưng Thịnh.";

        editor.KeywordsText = "minh phát\nHưng Thịnh";
        Assert.Empty(Hits(editor));

        time.Advance(_debounce);
        await editor.WhenPreviewUpdatedAsync();

        Assert.Equal(["Minh Phát", "Hưng Thịnh"], Hits(editor));
        Assert.Equal(editor.PreviewText, Joined(editor));
        Assert.False(editor.PreviewTimedOut);
    }

    [Fact]
    public async Task Typing_RestartsThePauseAsync()
    {
        var time = new ManualTimeProvider();
        RuleEditorViewModel editor = RuleEditorHarness.Add(time);
        editor.PreviewText = "Công ty A";
        editor.KeywordsText = "A";

        time.Advance(TimeSpan.FromMilliseconds(200));
        editor.KeywordsText = "Công";
        time.Advance(TimeSpan.FromMilliseconds(200));
        Assert.Empty(Hits(editor));

        time.Advance(TimeSpan.FromMilliseconds(100));
        await editor.WhenPreviewUpdatedAsync();

        Assert.Equal(["Công"], Hits(editor));
    }

    [Fact]
    public async Task CaseSensitiveAndWholeWord_ApplyToThePreviewAsync()
    {
        var time = new ManualTimeProvider();
        RuleEditorViewModel editor = RuleEditorHarness.Add(time);
        editor.PreviewText = "An An2 an";
        editor.KeywordsText = "An";

        time.Advance(_debounce);
        await editor.WhenPreviewUpdatedAsync();
        Assert.Equal(["An", "an"], Hits(editor));

        editor.CaseSensitive = true;
        time.Advance(_debounce);
        await editor.WhenPreviewUpdatedAsync();
        Assert.Equal(["An"], Hits(editor));

        editor.WholeWord = false;
        time.Advance(_debounce);
        await editor.WhenPreviewUpdatedAsync();
        Assert.Equal(["An", "An"], Hits(editor));
    }

    [Fact]
    public async Task Pattern_IsMarkedAsync()
    {
        var time = new ManualTimeProvider();
        RuleEditorViewModel editor = RuleEditorHarness.Add(time);
        editor.SelectedType = CustomRuleType.Pattern;
        editor.PatternText = "KH-####";

        time.Advance(_debounce);
        await editor.WhenPreviewUpdatedAsync();

        Assert.Equal(["KH-1024", "KH-2048"], Hits(editor));
        Assert.Equal(editor.PreviewText, Joined(editor));
    }

    [Fact]
    public async Task Label_MarksTheValueAfterTheLabelAsync()
    {
        var time = new ManualTimeProvider();
        RuleEditorViewModel editor = RuleEditorHarness.Add(time);
        editor.SelectedType = CustomRuleType.Label;
        Assert.Equal(Strings.Rules_Editor_Preview_Label_Text, editor.PreviewText);
        editor.Labels[0].Text = "Người liên hệ:";
        editor.AddLabelCommand.Execute(null);
        editor.Labels[1].Text = "Đầu mối:";

        time.Advance(_debounce);
        await editor.WhenPreviewUpdatedAsync();

        Assert.Equal(["Lê Văn Tùng, SĐT 0912 345 678", "Phạm Thị Lan (phòng mua hàng)"], Hits(editor).Select(hit => hit.Trim()));
        Assert.Equal(editor.PreviewText, Joined(editor));
    }

    [Fact]
    public async Task InvalidRule_MarksNothingAsync()
    {
        var time = new ManualTimeProvider();
        RuleEditorViewModel editor = RuleEditorHarness.Add(time);
        editor.SelectedType = CustomRuleType.Pattern;
        editor.IsRegex = true;
        editor.PatternText = "(";

        time.Advance(_debounce);
        await editor.WhenPreviewUpdatedAsync();

        Assert.Empty(Hits(editor));
        Assert.Equal(editor.PreviewText, Joined(editor));
    }

    [Fact]
    public async Task ChangingTheSampleText_ShowsItAtOnceAndMarksItAfterThePauseAsync()
    {
        var time = new ManualTimeProvider();
        RuleEditorViewModel editor = RuleEditorHarness.Add(time);
        editor.KeywordsText = "Lan";
        time.Advance(_debounce);
        await editor.WhenPreviewUpdatedAsync();

        editor.PreviewText = "Chị Lan, anh Tùng";
        Assert.Equal("Chị Lan, anh Tùng", Joined(editor));
        Assert.Empty(Hits(editor));

        time.Advance(_debounce);
        await editor.WhenPreviewUpdatedAsync();
        Assert.Equal(["Lan"], Hits(editor));
    }

    [Fact]
    public async Task EmptySample_HasNoPiecesAsync()
    {
        var time = new ManualTimeProvider();
        RuleEditorViewModel editor = RuleEditorHarness.Add(time);
        editor.KeywordsText = "A";

        editor.PreviewText = string.Empty;
        time.Advance(_debounce);
        await editor.WhenPreviewUpdatedAsync();

        Assert.Empty(editor.PreviewPieces);
    }

    [Fact]
    public void SampleText_FollowsTheKindUntilTheUserWritesOwnText()
    {
        RuleEditorViewModel editor = RuleEditorHarness.Add();

        editor.SelectedType = CustomRuleType.Pattern;
        Assert.Equal(Strings.Rules_Editor_Preview_Pattern_Text, editor.PreviewText);

        editor.SelectedType = CustomRuleType.Label;
        Assert.Equal(Strings.Rules_Editor_Preview_Label_Text, editor.PreviewText);

        editor.PreviewText = "Văn bản của tôi";
        editor.SelectedType = CustomRuleType.Keyword;
        Assert.Equal("Văn bản của tôi", editor.PreviewText);
    }

    [Theory]
    [InlineData(CustomRuleType.Column)]
    [InlineData(CustomRuleType.RowCondition)]
    public async Task TableRules_HaveNoPreview_ButANoteAsync(CustomRuleType type)
    {
        var time = new ManualTimeProvider();
        RuleEditorViewModel editor = RuleEditorHarness.Add(time);
        editor.KeywordsText = "A";

        editor.SelectedType = type;
        editor.HeaderContains = "Địa chỉ";
        editor.ColumnHeader = "Phân loại";
        editor.ConditionValue = "Nội bộ";
        time.Advance(_debounce);
        await editor.WhenPreviewUpdatedAsync();

        Assert.False(editor.IsPreviewAvailable);
        Assert.Empty(Hits(editor));
        Assert.StartsWith(Strings.Rules_Editor_TableNote_Text, editor.TableRuleNote, StringComparison.Ordinal);
        Assert.Contains(type == CustomRuleType.Column ? "\"Địa chỉ\"" : "\"Phân loại\" bằng \"Nội bộ\"", editor.TableRuleNote, StringComparison.Ordinal);
    }

    [Fact]
    public void TableNote_WithoutTheCondition_IsOnlyTheGeneralNote()
    {
        RuleEditorViewModel editor = RuleEditorHarness.Add();

        editor.SelectedType = CustomRuleType.Column;

        Assert.Equal(Strings.Rules_Editor_TableNote_Text, editor.TableRuleNote);
    }

    [Fact]
    public void Dispose_CancelsThePendingPreview()
    {
        var time = new ManualTimeProvider();
        RuleEditorViewModel editor = RuleEditorHarness.Add(time);
        editor.KeywordsText = "A";
        Assert.True(time.PendingTimers > 0);

        editor.Dispose();

        Assert.Equal(0, time.PendingTimers);
    }

    [Fact]
    public async Task Edit_ShowsTheMarksOfTheExistingRuleAsync()
    {
        var time = new ManualTimeProvider();
        RuleEditorViewModel editor = RuleEditorHarness.Edit(RulesHarness.Keyword("c1", "KH", "Minh Phát"), time);
        editor.PreviewText = "Công ty Minh Phát";

        time.Advance(_debounce);
        await editor.WhenPreviewUpdatedAsync();

        Assert.Equal(["Minh Phát"], Hits(editor));
    }
}
