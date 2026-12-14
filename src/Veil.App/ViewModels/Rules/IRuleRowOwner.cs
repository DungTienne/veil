using Veil.Core.Model;

namespace Veil.App.ViewModels.Rules;

/// <summary>What the rows of the rules page ask of the page: saving what the user changed in a row.</summary>
internal interface IRuleRowOwner
{
    /// <summary>A built-in row was changed by the user; save it and put the previous values back when that fails.</summary>
    /// <param name="row">The row.</param>
    /// <param name="previousEnabled">The value before the change.</param>
    /// <param name="previousMethod">The method before the change.</param>
    void OnBuiltInChanged(BuiltInRuleRowViewModel row, bool previousEnabled, RedactionMethod previousMethod);

    /// <summary>The switch of a custom rule row was changed by the user; save it and put the previous value back when that fails.</summary>
    /// <param name="row">The row.</param>
    /// <param name="previousEnabled">The value before the change.</param>
    void OnCustomEnabledChanged(CustomRuleRowViewModel row, bool previousEnabled);

    /// <summary>Opens the form to change a custom rule.</summary>
    /// <param name="row">The row.</param>
    Task EditCustomRuleAsync(CustomRuleRowViewModel row);

    /// <summary>Adds a copy of a custom rule.</summary>
    /// <param name="row">The row.</param>
    Task DuplicateCustomRuleAsync(CustomRuleRowViewModel row);

    /// <summary>Deletes a custom rule (with an undo).</summary>
    /// <param name="row">The row.</param>
    Task DeleteCustomRuleAsync(CustomRuleRowViewModel row);

    /// <summary>Removes a value from the allowlist (with an undo).</summary>
    /// <param name="entry">The entry.</param>
    Task RemoveAllowlistEntryAsync(AllowlistEntryViewModel entry);
}
