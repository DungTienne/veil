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
}
