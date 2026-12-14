namespace Veil.App.ViewModels.Rules;

/// <summary>The five kinds of rule a user can define.</summary>
public enum CustomRuleType
{
    /// <summary>One or more words or phrases.</summary>
    Keyword,

    /// <summary>A mask (# is a digit, A is a letter) or a regular expression.</summary>
    Pattern,

    /// <summary>Every cell under a spreadsheet column whose header matches.</summary>
    Column,

    /// <summary>Whole rows where one column holds a given value.</summary>
    RowCondition,

    /// <summary>The value that follows a label such as "Họ tên:".</summary>
    Label,
}
