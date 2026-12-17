using System.Collections.ObjectModel;
using System.Globalization;
using System.Text;
using Veil.App.Resources;
using Veil.Core.Model;

namespace Veil.App.ViewModels.Rules;

/// <summary>A section of "Tự nhận diện": the built-in kinds of one category, under a heading.</summary>
public sealed class BuiltInRuleGroupViewModel
{
    private static readonly CompositeFormat _countFormat = CompositeFormat.Parse(Strings.Rules_Group_Count_Format);

    internal BuiltInRuleGroupViewModel(FindingCategory category, IReadOnlyList<BuiltInRuleRowViewModel> rows)
    {
        Category = category;
        Title = TitleFor(category);
        CountText = string.Format(CultureInfo.CurrentCulture, _countFormat, rows.Count);
        Rows = new ReadOnlyCollection<BuiltInRuleRowViewModel>([.. rows]);
    }

    /// <summary>Gets the category the section shows.</summary>
    public FindingCategory Category { get; }

    /// <summary>Gets the heading of the section, for example "Giấy tờ tùy thân".</summary>
    public string Title { get; }

    /// <summary>Gets the number of kinds of the section as text, for example "7 loại".</summary>
    public string CountText { get; }

    /// <summary>Gets the rows of the section, in display order.</summary>
    public IReadOnlyList<BuiltInRuleRowViewModel> Rows { get; }

    private static string TitleFor(FindingCategory category) => category switch
    {
        FindingCategory.Contact => Strings.Rules_Group_Contact_Title_Text,
        FindingCategory.Identity => Strings.Rules_Group_Identity_Title_Text,
        FindingCategory.Finance => Strings.Rules_Group_Finance_Title_Text,
        FindingCategory.Other => Strings.Rules_Group_Other_Title_Text,
        _ => Strings.Kind_Custom_Name,
    };
}
