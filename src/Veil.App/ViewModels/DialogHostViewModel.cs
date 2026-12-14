using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Veil.App.ViewModels.Dialogs;

namespace Veil.App.ViewModels;

/// <summary>
/// State of the dialog overlay in the main window. It shows one dialog at a time (a confirmation or any
/// <see cref="DialogContentViewModel{TResult}"/>); further requests queue up in the order they were made. It holds no UI
/// types, so it can be tested without a window.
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

    /// <summary>Gets the message of the open confirmation dialog.</summary>
    [ObservableProperty]
    public partial string Message { get; private set; } = string.Empty;

    /// <summary>Gets the text of the primary (accent) button of the confirmation dialog.</summary>
    [ObservableProperty]
    public partial string PrimaryText { get; private set; } = string.Empty;

    /// <summary>Gets the text of the close button of the confirmation dialog.</summary>
    [ObservableProperty]
    public partial string CloseText { get; private set; } = string.Empty;

    /// <summary>Gets the content of the open dialog; null for a confirmation dialog or when none is open.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasContent), nameof(IsConfirmation))]
    public partial DialogContentViewModel? Content { get; private set; }

    /// <summary>Gets how wide the card of the open dialog may be.</summary>
    [ObservableProperty]
    public partial double MaxCardWidth { get; private set; } = DialogContentViewModel.DefaultMaxWidth;

    /// <summary>Gets a value indicating whether the open dialog shows <see cref="Content"/>.</summary>
    public bool HasContent => Content is not null;

    /// <summary>Gets a value indicating whether the dialog shown is a confirmation (message and two buttons).</summary>
    public bool IsConfirmation => Content is null;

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
            Content = null;
            MaxCardWidth = DialogContentViewModel.DefaultMaxWidth;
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

    /// <summary>
    /// Opens a dialog with its own content, or queues behind the open one, and waits until the content closes. Call it from the
    /// UI thread. The content decides when it closes (its buttons); Esc cancels it and Enter runs its primary action.
    /// </summary>
    /// <typeparam name="TResult">The result of the content.</typeparam>
    /// <param name="content">The content; one object serves one dialog.</param>
    /// <param name="ct">Closes the dialog (or leaves the queue) and throws <see cref="OperationCanceledException"/>.</param>
    /// <returns>The result of the content; <c>default</c> when the user cancelled.</returns>
    public async Task<TResult?> ShowAsync<TResult>(DialogContentViewModel<TResult> content, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(content);

        await _gate.WaitAsync(ct);
        try
        {
            Title = content.Title;
            Message = string.Empty;
            PrimaryText = string.Empty;
            CloseText = string.Empty;
            Content = content;
            MaxCardWidth = content.MaxWidth;
            IsOpen = true;

            return await content.Completion.WaitAsync(ct);
        }
        finally
        {
            // A cancelled wait leaves the content open; closing it stops anything it still does.
            content.Cancel();
            IsOpen = false;
            Content = null;
            _gate.Release();
        }
    }

    /// <inheritdoc />
    public void Dispose() => _gate.Dispose();

    // Enter and the primary button.
    [RelayCommand]
    private void Confirm()
    {
        if (Content is { } content)
        {
            if (content.AcceptCommand.CanExecute(null))
            {
                content.AcceptCommand.Execute(null);
            }
        }
        else
        {
            _answer?.TrySetResult(true);
        }
    }

    // Esc and the close button.
    [RelayCommand]
    private void Close()
    {
        if (Content is { } content)
        {
            content.Cancel();
        }
        else
        {
            _answer?.TrySetResult(false);
        }
    }
}
