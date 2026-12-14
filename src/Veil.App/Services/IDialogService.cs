using Veil.App.ViewModels.Dialogs;

namespace Veil.App.Services;

/// <summary>Shows modal dialogs on top of the main window.</summary>
public interface IDialogService
{
    /// <summary>
    /// Shows a confirmation dialog and waits for the answer. Only one dialog is open at a time: a call made while
    /// another dialog is open waits until that one is answered.
    /// </summary>
    /// <param name="title">The dialog title.</param>
    /// <param name="message">The text under the title.</param>
    /// <param name="primaryText">The text of the accent button (Enter).</param>
    /// <param name="closeText">The text of the other button (Esc).</param>
    /// <param name="ct">Closes the dialog (or leaves the queue) and throws <see cref="OperationCanceledException"/>.</param>
    /// <returns>True when the user chose the primary button; false for the close button or Esc.</returns>
    Task<bool> ConfirmAsync(string title, string message, string primaryText, string closeText, CancellationToken ct = default);

    /// <summary>
    /// Shows a dialog with its own content in the same overlay and waits until the content closes. It takes its turn in the
    /// same queue as <see cref="ConfirmAsync"/>. Esc cancels the content and Enter runs its primary action.
    /// </summary>
    /// <typeparam name="TResult">The result of the content.</typeparam>
    /// <param name="content">The content; one object serves one dialog.</param>
    /// <param name="ct">Closes the dialog (or leaves the queue) and throws <see cref="OperationCanceledException"/>.</param>
    /// <returns>The result of the content; <c>default</c> when the user cancelled.</returns>
    Task<TResult?> ShowAsync<TResult>(DialogContentViewModel<TResult> content, CancellationToken ct = default);
}
