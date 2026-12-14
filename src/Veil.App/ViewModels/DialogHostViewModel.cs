using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Veil.App.ViewModels;

/// <summary>
/// State of the dialog overlay in the main window. It shows one dialog at a time; further requests queue up in the order
/// they were made. It holds no UI types, so it can be tested without a window.
/// </summary>
public sealed partial class DialogHostViewModel : ViewModelBase, IDisposable
{
    private readonly SemaphoreSlim _gate = new(1, 1);
    private TaskCompletionSource<bool>? _answer;

    /// <summary>Gets a value indicating whether a dialog is open.</summary>
    [ObservableProperty]
    public partial bool IsOpen { get; private set; }

    /// <summary>Gets the title of the open dialog.</summary>
    [ObservableProperty]
    public partial string Title { get; private set; } = string.Empty;

    /// <summary>Gets the message of the open dialog.</summary>
    [ObservableProperty]
    public partial string Message { get; private set; } = string.Empty;

    /// <summary>Gets the text of the primary (accent) button.</summary>
    [ObservableProperty]
    public partial string PrimaryText { get; private set; } = string.Empty;

    /// <summary>Gets the text of the close button.</summary>
    [ObservableProperty]
    public partial string CloseText { get; private set; } = string.Empty;

    /// <summary>
    /// Opens a confirmation dialog, or queues behind the open one, and waits for the answer. Call it from the UI thread.
    /// </summary>
    /// <param name="title">The dialog title.</param>
    /// <param name="message">The text under the title.</param>
    /// <param name="primaryText">The text of the primary button.</param>
    /// <param name="closeText">The text of the close button.</param>
    /// <param name="ct">Closes the dialog (or leaves the queue) and throws <see cref="OperationCanceledException"/>.</param>
    /// <returns>True for the primary button; false for the close button or Esc.</returns>
    public async Task<bool> ConfirmAsync(string title, string message, string primaryText, string closeText, CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(title);
        ArgumentNullException.ThrowIfNull(message);
        ArgumentException.ThrowIfNullOrWhiteSpace(primaryText);
        ArgumentException.ThrowIfNullOrWhiteSpace(closeText);

        await _gate.WaitAsync(ct);
        try
        {
            // Continuations run asynchronously so a click handler never runs the caller's code inline.
            var answer = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            _answer = answer;
            Title = title;
            Message = message;
            PrimaryText = primaryText;
            CloseText = closeText;
            IsOpen = true;

            using (ct.Register(() => answer.TrySetCanceled(ct)))
            {
                return await answer.Task;
            }
        }
        finally
        {
            IsOpen = false;
            _answer = null;
            _gate.Release();
        }
    }

    /// <inheritdoc />
    public void Dispose() => _gate.Dispose();

    [RelayCommand]
    private void Confirm() => _answer?.TrySetResult(true);

    [RelayCommand]
    private void Close() => _answer?.TrySetResult(false);
}
