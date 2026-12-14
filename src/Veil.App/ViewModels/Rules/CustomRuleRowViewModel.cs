using System.Globalization;
using System.Text;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Veil.App.Resources;
using Veil.Core.Detection;
using Veil.Core.Model;

namespace Veil.App.ViewModels.Rules;

/// <summary>A row of the table of custom rules: name, kind, a summary of the condition, the method and the switch.</summary>
public sealed partial class CustomRuleRowViewModel : ViewModelBase
{
    private const int ShownKeywords = 2;

    // Parsed once: the strings come from resources, which do not change while the app runs.
    private static readonly CompositeFormat _columnFormat = CompositeFormat.Parse(Strings.Rules_Condition_Column_Format);
    private static readonly CompositeFormat _rowFormat = CompositeFormat.Parse(Strings.Rules_Condition_Row_Format);
    private static readonly CompositeFormat _moreFormat = CompositeFormat.Parse(Strings.Rules_Condition_More_Format);

    private readonly IRuleRowOwner _owner;

    // True while the row is set from outside (the profile changed, or a failed save is put back): no save is asked for.
    private bool _applying;

    internal CustomRuleRowViewModel(Rule rule, IRuleRowOwner owner)
    {
        ArgumentNullException.ThrowIfNull(rule);
        ArgumentNullException.ThrowIfNull(owner);

        _owner = owner;
        RuleId = rule.Id;
        Type = CustomRuleTypeInfo.Of(rule) ?? throw new ArgumentException("The rule is not a custom rule.", nameof(rule));
        TypeText = CustomRuleTypeInfo.TableText(Type);
        TypeIconName = CustomRuleTypeInfo.IconName(Type);

        Rule = rule;
        Apply(rule);
    }

    /// <summary>Gets the id of the rule in the profile.</summary>
    public string RuleId { get; }

    /// <summary>Gets the kind of the rule.</summary>
    public CustomRuleType Type { get; }

    /// <summary>Gets the name of the kind, for example "Từ khóa / danh sách".</summary>
    public string TypeText { get; }

    /// <summary>Gets the icon name of the kind; the view resolves the <c>Icon.&lt;name&gt;.regular</c> resource.</summary>
    public string TypeIconName { get; }

    /// <summary>Gets the rule as it is stored now.</summary>
    public Rule Rule { get; private set; }

    /// <summary>Gets the name of the rule.</summary>
    [ObservableProperty]
    public partial string Name { get; private set; } = string.Empty;

    /// <summary>Gets a summary of what the rule looks for, for example "Công ty A, Công ty B, +8".</summary>
    [ObservableProperty]
    public partial string Condition { get; private set; } = string.Empty;

    /// <summary>Gets a value indicating whether <see cref="Condition"/> is a pattern, shown in a fixed-width font.</summary>
    [ObservableProperty]
    public partial bool IsConditionMono { get; private set; }

    /// <summary>Gets what the rule does to a value, for example "Mã giả nhất quán [KHACH_HANG_001]".</summary>
    [ObservableProperty]
    public partial string MethodText { get; private set; } = string.Empty;

    /// <summary>Gets the reason the rule cannot be used (it is in the file but is not valid), or null.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasInvalidReason))]
    public partial string? InvalidReason { get; private set; }

    /// <summary>Gets a value indicating whether <see cref="InvalidReason"/> has text.</summary>
    public bool HasInvalidReason => InvalidReason is not null;

    /// <summary>Gets or sets a value indicating whether the rule is used; changing it saves the profile.</summary>
    [ObservableProperty]
    public partial bool IsEnabled { get; set; }

    /// <summary>Sets the row from the rule, without asking for a save.</summary>
    /// <param name="rule">The rule as it is stored now.</param>
    internal void Apply(Rule rule)
    {
        _applying = true;
        try
        {
            Rule = rule;
            Name = rule.Name;
            IsEnabled = rule.Enabled;
            (Condition, IsConditionMono) = Summarize(rule);
            MethodText = DescribeMethod(rule);
            CustomRuleError error = CustomRuleValidator.Validate(rule);
            InvalidReason = error == CustomRuleError.None ? null : RuleErrorText.For(error);
        }
        finally
        {
            _applying = false;
        }
    }

    /// <summary>Puts back the value after a save failed, without asking for another save.</summary>
    /// <param name="enabled">The value to show.</param>
    internal void Restore(bool enabled)
    {
        _applying = true;
        try
        {
            IsEnabled = enabled;
        }
        finally
        {
            _applying = false;
        }
    }

    partial void OnIsEnabledChanged(bool oldValue, bool newValue)
    {
        if (!_applying)
        {
            _owner.OnCustomEnabledChanged(this, oldValue);
        }
    }

    [RelayCommand]
    private Task EditAsync() => _owner.EditCustomRuleAsync(this);

    [RelayCommand]
    private Task DuplicateAsync() => _owner.DuplicateCustomRuleAsync(this);

    [RelayCommand]
    private Task DeleteAsync() => _owner.DeleteCustomRuleAsync(this);

    private static (string Text, bool IsMono) Summarize(Rule rule) => rule switch
    {
        KeywordRule keyword => (SummarizeKeywords(keyword.Values), false),
        PatternRule pattern => (pattern.Pattern, true),
        ColumnRule column => (string.Format(CultureInfo.CurrentCulture, _columnFormat, column.HeaderContains), false),
        RowConditionRule row => (string.Format(CultureInfo.CurrentCulture, _rowFormat, row.ColumnHeader, row.Value), false),
        LabelRule label => (string.Join(Strings.Common_ListSeparator_Text, label.Labels), false),
        _ => (string.Empty, false),
    };

    // The first two keywords, then the number of the others.
    private static string SummarizeKeywords(IReadOnlyList<string> values)
    {
        List<string> shown = [.. values.Where(value => !string.IsNullOrWhiteSpace(value)).Select(value => value.Trim())];
        if (shown.Count <= ShownKeywords)
        {
            return string.Join(Strings.Common_ListSeparator_Text, shown);
        }

        string more = string.Format(CultureInfo.CurrentCulture, _moreFormat, shown.Count - ShownKeywords);
        return string.Join(Strings.Common_ListSeparator_Text, shown.Take(ShownKeywords)) + Strings.Common_ListSeparator_Text + more;
    }

    private static string DescribeMethod(Rule rule) =>
        RedactionMethodTexts.Summary(rule.Redaction.Method, FindingKind.Custom, rule.Redaction.Label, rowCondition: rule is RowConditionRule);
}
