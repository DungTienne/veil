namespace Veil.Core.Detection;

/// <summary>Why a user-defined rule cannot be used. The message shown to the user is chosen by the App.</summary>
public enum CustomRuleError
{
    /// <summary>The rule is valid.</summary>
    None,

    /// <summary>A keyword rule has no keyword (the list is empty or all entries are blank).</summary>
    NoValues,

    /// <summary>A pattern rule has a blank pattern.</summary>
    EmptyPattern,

    /// <summary>A pattern rule is marked as a regular expression but does not parse.</summary>
    InvalidRegex,

    /// <summary>A label rule ends after a number of words but the number is below 1.</summary>
    InvalidWordCount,

    /// <summary>A label rule has no label (the list is empty or all entries are blank).</summary>
    NoLabels,

    /// <summary>A column rule or a row condition rule has a blank column header.</summary>
    NoColumnHeader,

    /// <summary>A row condition rule has a blank value to compare with.</summary>
    NoConditionValue,
}
