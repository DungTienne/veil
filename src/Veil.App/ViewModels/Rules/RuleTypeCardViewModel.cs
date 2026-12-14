using CommunityToolkit.Mvvm.ComponentModel;

namespace Veil.App.ViewModels.Rules;

/// <summary>One of the five cards that choose the kind of a rule in the rule form.</summary>
public sealed partial class RuleTypeCardViewModel : ViewModelBase
{
    internal RuleTypeCardViewModel(CustomRuleType type)
    {
        Type = type;
        Title = CustomRuleTypeInfo.CardTitle(type);
        Caption = CustomRuleTypeInfo.CardCaption(type);
        IconName = CustomRuleTypeInfo.IconName(type);
    }

    /// <summary>Gets the kind the card stands for.</summary>
    public CustomRuleType Type { get; }

    /// <summary>Gets the title of the card.</summary>
    public string Title { get; }

    /// <summary>Gets the line under the title.</summary>
    public string Caption { get; }

    /// <summary>Gets the icon name; the view resolves the <c>Icon.&lt;name&gt;.regular</c> resource.</summary>
    public string IconName { get; }

    /// <summary>Gets a value indicating whether the card is the chosen one.</summary>
    [ObservableProperty]
    public partial bool IsSelected { get; internal set; }
}
