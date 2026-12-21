using System.Windows.Input;

namespace Veil.App.ViewModels.Restore;

/// <summary>
/// A view model that holds a list of <see cref="RestoreFuzzyItemViewModel"/> rows (the Restore page and the restore area of the
/// paste text page). The shared row template binds its accept and skip buttons to these commands, with the row as the parameter.
/// </summary>
public interface IFuzzyReviewHost
{
    /// <summary>Gets the command that accepts a row (or takes the choice back when it is already accepted).</summary>
    ICommand AcceptItemCommand { get; }

    /// <summary>Gets the command that skips a row (or takes the choice back when it is already skipped).</summary>
    ICommand SkipItemCommand { get; }
}
