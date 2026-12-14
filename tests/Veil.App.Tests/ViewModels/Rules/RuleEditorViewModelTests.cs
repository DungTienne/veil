using Veil.App.Resources;
using Veil.App.ViewModels;
using Veil.App.ViewModels.Rules;
using Veil.Core.Detection;
using Veil.Core.Model;
using Xunit;

namespace Veil.App.Tests.ViewModels.Rules;

public sealed class RuleEditorViewModelTests
{
    [Fact]
    public void New_IsAnEmptyKeywordForm_WithoutErrorsShownYet()
    {
        RuleEditorViewModel editor = RuleEditorHarness.Add();

        Assert.False(editor.IsEditing);
        Assert.Equal(Strings.Rules_Editor_Add_Title, editor.Title);
        Assert.Equal(Strings.Rules_Editor_Add_Button, editor.PrimaryText);
        Assert.Equal(720, editor.MaxWidth);
        Assert.Equal(CustomRuleType.Keyword, editor.SelectedType);
        Assert.Equal(5, editor.TypeCards.Count);
        Assert.Equal(CustomRuleType.Keyword, editor.TypeCards.Single(card => card.IsSelected).Type);
        Assert.False(editor.CaseSensitive);
        Assert.True(editor.WholeWord);
        Assert.Equal(3, editor.WordCount);
        Assert.Equal(RedactionMethod.Pseudonym, editor.Method);
        Assert.False(editor.CanAccept);
        Assert.Null(editor.NameError);
        Assert.Null(editor.FieldError);
    }

    [Fact]
    public void TypeCards_HaveIconsAndTexts()
    {
        RuleEditorViewModel editor = RuleEditorHarness.Add();

        Assert.Equal(["text_t", "slash_forward", "table", "filter", "tag"], editor.TypeCards.Select(card => card.IconName));
        Assert.Equal(["Từ khóa", "Mẫu", "Theo cột", "Điều kiện dòng", "Sau nhãn"], editor.TypeCards.Select(card => card.Title));
        Assert.All(editor.TypeCards, card => Assert.NotEmpty(card.Caption));
    }

    [Fact]
    public void Name_Required_ErrorShowsAfterTheUserTouchedIt()
    {
        RuleEditorViewModel editor = RuleEditorHarness.Add();
        editor.KeywordsText = "A";

        editor.Name = "Tên";
        Assert.True(editor.CanAccept);
        Assert.Null(editor.NameError);

        editor.Name = "   ";
        Assert.False(editor.CanAccept);
        Assert.Equal(Strings.Rules_Editor_NameRequired_Text, editor.NameError);
        Assert.True(editor.HasNameError);
    }

    [Theory]
    [InlineData("Tên KH")]
    [InlineData("tên kh")]
    [InlineData("  TÊN KH  ")]
    public void Name_TakenByAnotherRule_IsRefusedWithoutRegardToCase(string name)
    {
        RuleEditorViewModel editor = RuleEditorHarness.Add(null, "Tên KH", "Mã KH");
        editor.KeywordsText = "A";

        editor.Name = name;

        Assert.False(editor.CanAccept);
        Assert.Equal(Strings.Rules_Editor_NameTaken_Text, editor.NameError);
    }

    [Fact]
    public void Name_IsUniqueCheckedAgainstOtherNamesOnly()
    {
        RuleEditorViewModel editor = RuleEditorHarness.Edit(RulesHarness.Keyword("c1", "Tên KH", "A"), null, "Mã KH");

        editor.Name = "Tên KH";

        Assert.True(editor.CanAccept);
        Assert.Null(editor.NameError);
    }

    [Fact]
    public async Task Accept_WhileInvalid_ShowsBothErrorsAndStaysOpenAsync()
    {
        RuleEditorViewModel editor = RuleEditorHarness.Add();

        await editor.AcceptCommand.ExecuteAsync(null);

        Assert.False(editor.IsClosed);
        Assert.Equal(Strings.Rules_Editor_NameRequired_Text, editor.NameError);
        Assert.Equal(RuleErrorText.For(CustomRuleError.NoValues), editor.FieldError);
    }

    [Fact]
    public void FieldError_ShowsAfterTheFieldIsTouched_AndOnlyForTheKindShown()
    {
        RuleEditorViewModel editor = RuleEditorHarness.Add();
        editor.Name = "Tên";

        editor.KeywordsText = "A";
        editor.KeywordsText = " \n ";
        Assert.Equal(RuleErrorText.For(CustomRuleError.NoValues), editor.FieldError);
        Assert.False(editor.CanAccept);

        editor.SelectedType = CustomRuleType.Column;
        Assert.Null(editor.FieldError);
        Assert.False(editor.CanAccept);

        editor.HeaderContains = " ";
        Assert.Equal(RuleErrorText.For(CustomRuleError.NoColumnHeader), editor.FieldError);

        editor.HeaderContains = "Địa chỉ";
        Assert.Null(editor.FieldError);
        Assert.True(editor.CanAccept);
    }

    [Fact]
    public void Validation_PatternAndRegex()
    {
        RuleEditorViewModel editor = RuleEditorHarness.Add();
        editor.Name = "Mã";
        editor.SelectedType = CustomRuleType.Pattern;

        editor.PatternText = " ";
        Assert.Equal(RuleErrorText.For(CustomRuleError.EmptyPattern), editor.FieldError);

        editor.IsRegex = true;
        editor.PatternText = "(";
        Assert.Equal(RuleErrorText.For(CustomRuleError.InvalidRegex), editor.FieldError);
        Assert.False(editor.CanAccept);

        editor.PatternText = "KH-\\d+";
        Assert.Null(editor.FieldError);
        Assert.True(editor.CanAccept);
    }

    [Fact]
    public void Validation_RowCondition()
    {
        RuleEditorViewModel editor = RuleEditorHarness.Add();
        editor.Name = "Dòng";
        editor.SelectedType = CustomRuleType.RowCondition;

        editor.ColumnHeader = " ";
        Assert.Equal(RuleErrorText.For(CustomRuleError.NoColumnHeader), editor.FieldError);

        editor.ColumnHeader = "Phân loại";
        Assert.Equal(RuleErrorText.For(CustomRuleError.NoConditionValue), editor.FieldError);

        editor.ConditionValue = "Nội bộ";
        Assert.Null(editor.FieldError);
        Assert.True(editor.CanAccept);
    }

    [Fact]
    public void Validation_Label()
    {
        RuleEditorViewModel editor = RuleEditorHarness.Add();
        editor.Name = "Người";
        editor.SelectedType = CustomRuleType.Label;
        Assert.Single(editor.Labels);

        editor.Labels[0].Text = " ";
        Assert.Equal(RuleErrorText.For(CustomRuleError.NoLabels), editor.FieldError);

        editor.Labels[0].Text = "Họ tên:";
        Assert.Null(editor.FieldError);

        editor.LabelEnd = LabelValueEnd.WordCount;
        editor.WordCount = 0;
        Assert.Equal(RuleErrorText.For(CustomRuleError.InvalidWordCount), editor.FieldError);
        Assert.False(editor.CanAccept);

        editor.WordCount = 2;
        Assert.True(editor.CanAccept);
    }

    [Fact]
    public void Labels_AddAndRemove_KeepAtLeastOneBox()
    {
        RuleEditorViewModel editor = RuleEditorHarness.Add();
        editor.SelectedType = CustomRuleType.Label;

        editor.AddLabelCommand.Execute(null);
        Assert.Equal(2, editor.Labels.Count);

        editor.RemoveLabelCommand.Execute(editor.Labels[0]);
        editor.RemoveLabelCommand.Execute(editor.Labels[0]);

        Assert.Single(editor.Labels);
        Assert.Equal(string.Empty, editor.Labels[0].Text);
    }

    [Fact]
    public void LabelEnd_SegmentedFlagsFollowAndSet()
    {
        RuleEditorViewModel editor = RuleEditorHarness.Add();

        Assert.True(editor.IsLabelEndOfLine);

        editor.IsLabelEndPunctuation = true;
        Assert.Equal(LabelValueEnd.Punctuation, editor.LabelEnd);
        Assert.False(editor.IsLabelEndOfLine);

        editor.IsLabelEndOfLine = false;
        Assert.Equal(LabelValueEnd.Punctuation, editor.LabelEnd);

        editor.IsLabelEndWordCount = true;
        Assert.Equal(LabelValueEnd.WordCount, editor.LabelEnd);
    }

    [Fact]
    public void LabelText_FollowsTheNameUntilTheUserEditsIt()
    {
        RuleEditorViewModel editor = RuleEditorHarness.Add();

        editor.Name = "Người liên hệ";
        Assert.Equal("NGUOI_LIEN_HE", editor.LabelText);
        Assert.Contains("[NGUOI_LIEN_HE_001]", editor.SelectedMethod!.Text, StringComparison.Ordinal);

        editor.Name = "Người liên hệ chính";
        Assert.Equal("NGUOI_LIEN_HE_CHINH", editor.LabelText);

        editor.LabelText = "LIEN_HE";
        editor.Name = "Đầu mối";
        Assert.Equal("LIEN_HE", editor.LabelText);
        Assert.Contains("[LIEN_HE_001]", editor.SelectedMethod!.Text, StringComparison.Ordinal);
    }

    [Fact]
    public void LabelText_ClearedByTheUser_FollowsTheNameAgain()
    {
        RuleEditorViewModel editor = RuleEditorHarness.Add();
        editor.Name = "Người liên hệ";
        editor.LabelText = "LIEN_HE";

        editor.LabelText = "  ";
        Assert.Equal("NGUOI_LIEN_HE", editor.LabelText);

        editor.Name = "Đầu mối";
        Assert.Equal("DAU_MOI", editor.LabelText);
    }

    [Fact]
    public void Method_ListShowsSixMethods_LabelBoxOnlyForLabelAndPseudonym()
    {
        RuleEditorViewModel editor = RuleEditorHarness.Add();
        editor.Name = "Khách";

        Assert.Equal(6, editor.Methods.Count);
        Assert.True(editor.IsLabelTextVisible);

        editor.SelectedMethod = editor.Methods.Single(method => method.Method == RedactionMethod.MaskAll);
        Assert.False(editor.IsLabelTextVisible);
        Assert.Equal(RedactionMethod.MaskAll, editor.Method);

        editor.SelectedMethod = editor.Methods.Single(method => method.Method == RedactionMethod.Label);
        Assert.True(editor.IsLabelTextVisible);
        Assert.Equal("Thay bằng nhãn [KHACH]", editor.SelectedMethod.Text);
    }

    [Fact]
    public void Method_SurvivesTheListBeingRebuilt()
    {
        RuleEditorViewModel editor = RuleEditorHarness.Add();
        editor.SelectedMethod = editor.Methods.Single(method => method.Method == RedactionMethod.Fake);

        editor.Name = "Tên khác";
        editor.SelectedMethod = null;

        Assert.Equal(RedactionMethod.Fake, editor.Method);
    }

    [Fact]
    public void SwitchingTheType_KeepsTheNameAndTheMethod()
    {
        RuleEditorViewModel editor = RuleEditorHarness.Add();
        editor.Name = "Khách";
        editor.SelectedMethod = editor.Methods.Single(method => method.Method == RedactionMethod.MaskPartial);

        editor.SelectTypeCommand.Execute(CustomRuleType.RowCondition);

        Assert.Equal("Khách", editor.Name);
        Assert.Equal(RedactionMethod.MaskPartial, editor.Method);
        Assert.True(editor.IsRowCondition);
        Assert.False(editor.IsKeyword);
        Assert.Equal(CustomRuleType.RowCondition, editor.TypeCards.Single(card => card.IsSelected).Type);
        Assert.Equal(Strings.Rules_Method_RemoveRow_Name, editor.Methods[0].Text);
    }

    [Fact]
    public void Keywords_AreParsedOnePerLine_BlankAndRepeatedDropped()
    {
        RuleEditorViewModel editor = RuleEditorHarness.Add();
        editor.Name = "Khách";
        editor.KeywordsText = "Minh Phát\r\n\r\n  Hưng Thịnh \nminh phát\n\rAn Khang  ";

        var rule = Assert.IsType<KeywordRule>(editor.BuildRule());

        Assert.Equal(["Minh Phát", "Hưng Thịnh", "An Khang"], rule.Values);
    }

    [Fact]
    public void Keywords_CaseSensitive_KeepsRepeatsThatDifferInCase()
    {
        RuleEditorViewModel editor = RuleEditorHarness.Add();
        editor.KeywordsText = "ABC\nabc";
        editor.CaseSensitive = true;
        editor.WholeWord = false;

        var rule = Assert.IsType<KeywordRule>(editor.BuildRule());

        Assert.Equal(["ABC", "abc"], rule.Values);
        Assert.True(rule.CaseSensitive);
        Assert.False(rule.WholeWord);
    }

    [Fact]
    public void BuildRule_EachType()
    {
        RuleEditorViewModel editor = RuleEditorHarness.Add();
        editor.Name = " Quy tắc ";
        editor.SelectedMethod = editor.Methods.Single(method => method.Method == RedactionMethod.Label);

        editor.SelectedType = CustomRuleType.Pattern;
        editor.PatternText = "KH-####";
        editor.IsRegex = false;
        var pattern = Assert.IsType<PatternRule>(editor.BuildRule());
        Assert.Equal("KH-####", pattern.Pattern);
        Assert.False(pattern.IsRegex);
        Assert.Equal("Quy tắc", pattern.Name);
        Assert.Equal(new RedactionOptions(RedactionMethod.Label, "QUY_TAC"), pattern.Redaction);
        Assert.True(pattern.Enabled);
        Assert.StartsWith(RuleIds.CustomPrefix, pattern.Id, StringComparison.Ordinal);

        editor.SelectedType = CustomRuleType.Column;
        editor.HeaderContains = " Địa chỉ ";
        Assert.Equal("Địa chỉ", Assert.IsType<ColumnRule>(editor.BuildRule()).HeaderContains);

        editor.SelectedType = CustomRuleType.RowCondition;
        editor.ColumnHeader = "Phân loại";
        editor.ConditionValue = " Nội bộ ";
        var row = Assert.IsType<RowConditionRule>(editor.BuildRule());
        Assert.Equal(("Phân loại", "Nội bộ"), (row.ColumnHeader, row.Value));

        editor.SelectedType = CustomRuleType.Label;
        editor.Labels[0].Text = "Họ tên:";
        editor.AddLabelCommand.Execute(null);
        editor.Labels[1].Text = "Đầu mối:";
        editor.AddLabelCommand.Execute(null);
        editor.Labels[2].Text = "họ tên:";
        editor.LabelEnd = LabelValueEnd.WordCount;
        editor.WordCount = 4;
        var label = Assert.IsType<LabelRule>(editor.BuildRule());
        Assert.Equal(["Họ tên:", "Đầu mối:"], label.Labels);
        Assert.Equal((LabelValueEnd.WordCount, 4), (label.End, label.WordCount));

        Assert.Equal(pattern.Id, row.Id);
    }

    [Fact]
    public void BuildRule_MethodWithoutALabel_StoresNoLabel()
    {
        RuleEditorViewModel editor = RuleEditorHarness.Add();
        editor.Name = "Khách";
        editor.KeywordsText = "A";
        editor.SelectedMethod = editor.Methods.Single(method => method.Method == RedactionMethod.MaskAll);

        Assert.Equal(new RedactionOptions(RedactionMethod.MaskAll), editor.BuildRule().Redaction);
    }

    [Fact]
    public async Task Accept_Valid_ClosesWithTheRuleAsync()
    {
        RuleEditorViewModel editor = RuleEditorHarness.Add();
        editor.Name = "Khách";
        editor.KeywordsText = "A";
        Assert.True(editor.AcceptCommand.CanExecute(null));

        await editor.AcceptCommand.ExecuteAsync(null);

        Assert.True(editor.IsClosed);
        var rule = Assert.IsType<KeywordRule>(await editor.Completion);
        Assert.Equal("Khách", rule.Name);
        Assert.Equal(["A"], rule.Values);
    }

    [Fact]
    public async Task Accept_Invalid_CannotRun_AndCancelGivesNullAsync()
    {
        RuleEditorViewModel editor = RuleEditorHarness.Add();
        Assert.False(editor.AcceptCommand.CanExecute(null));

        editor.CancelCommand.Execute(null);

        Assert.Null(await editor.Completion);
    }

    [Fact]
    public void Edit_LoadsTheRule_AndKeepsIdAndSwitch()
    {
        var original = new KeywordRule("custom.abc", "Tên KH", Enabled: false, new RedactionOptions(RedactionMethod.Pseudonym, "TEN_KH"), ["A", "B"], CaseSensitive: true, WholeWord: false);
        RuleEditorViewModel editor = RuleEditorHarness.Edit(original);

        Assert.True(editor.IsEditing);
        Assert.Equal(Strings.Rules_Editor_Edit_Title, editor.Title);
        Assert.Equal(Strings.Rules_Editor_Save_Button, editor.PrimaryText);
        Assert.Equal("Tên KH", editor.Name);
        Assert.Equal("A\nB", editor.KeywordsText.Replace("\r", string.Empty, StringComparison.Ordinal));
        Assert.True(editor.CaseSensitive);
        Assert.False(editor.WholeWord);
        Assert.True(editor.CanAccept);

        var unchanged = Assert.IsType<KeywordRule>(editor.BuildRule());
        Assert.Equal(("custom.abc", "Tên KH", false), (unchanged.Id, unchanged.Name, unchanged.Enabled));
        Assert.Equal(["A", "B"], unchanged.Values);
        Assert.Equal(original.Redaction, unchanged.Redaction);

        editor.KeywordsText = "A";
        var changed = Assert.IsType<KeywordRule>(editor.BuildRule());
        Assert.Equal("custom.abc", changed.Id);
        Assert.False(changed.Enabled);
    }

    [Theory]
    [InlineData("TEN_KH", false)]
    [InlineData("KHACH", true)]
    public void Edit_LabelThatTheUserTyped_IsKeptWhenTheNameChanges(string storedLabel, bool expectedKept)
    {
        var original = new KeywordRule("custom.abc", "Tên KH", true, new RedactionOptions(RedactionMethod.Pseudonym, storedLabel), ["A"]);
        RuleEditorViewModel editor = RuleEditorHarness.Edit(original);
        Assert.Equal(storedLabel, editor.LabelText);

        editor.Name = "Tên khác";

        Assert.Equal(expectedKept ? storedLabel : "TEN_KHAC", editor.LabelText);
    }

    [Fact]
    public void Edit_EachType_LoadsItsFields()
    {
        var pattern = Assert.IsType<PatternRule>(RuleEditorHarness.Edit(RulesHarness.Pattern("c", "Mã", "A(\\d+)", isRegex: true)).BuildRule());
        Assert.Equal(("A(\\d+)", true), (pattern.Pattern, pattern.IsRegex));

        var column = Assert.IsType<ColumnRule>(RuleEditorHarness.Edit(RulesHarness.Column("c", "Cột", "Địa chỉ")).BuildRule());
        Assert.Equal("Địa chỉ", column.HeaderContains);

        var row = Assert.IsType<RowConditionRule>(RuleEditorHarness.Edit(RulesHarness.Row("c", "Dòng", "Phân loại", "Nội bộ")).BuildRule());
        Assert.False(row.Enabled);
        Assert.Equal(("Phân loại", "Nội bộ"), (row.ColumnHeader, row.Value));

        RuleEditorViewModel labelEditor = RuleEditorHarness.Edit(RulesHarness.Label("c", "Người", "Họ tên:", "Đầu mối:"));
        Assert.Equal(["Họ tên:", "Đầu mối:"], labelEditor.Labels.Select(item => item.Text));
        Assert.Equal(LabelValueEnd.EndOfLine, labelEditor.LabelEnd);
    }

    [Fact]
    public void Edit_BuiltInRule_IsRefused()
    {
        var builtIn = new BuiltInRule("builtin.phone", "Phone", true, new RedactionOptions(RedactionMethod.Pseudonym), FindingKind.Phone);

        Assert.Throws<ArgumentException>(() => RuleEditorHarness.Edit(builtIn));
    }
}
