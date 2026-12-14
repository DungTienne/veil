namespace Veil.App.ViewModels.Rules;

/// <summary>The kind of message the notice bar of the rules page shows.</summary>
public enum RulesNoticeKind
{
    /// <summary>No message.</summary>
    None,

    /// <summary>Something was done (a profile was imported or exported); nothing to undo.</summary>
    Info,

    /// <summary>Something went wrong (a change could not be saved); the old value is back.</summary>
    Error,

    /// <summary>A custom rule was deleted; the message offers to undo it.</summary>
    RuleDeleted,

    /// <summary>A value was removed from the allowlist; the message offers to undo it.</summary>
    AllowlistRemoved,
}
