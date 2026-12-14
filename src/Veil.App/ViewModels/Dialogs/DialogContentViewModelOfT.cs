namespace Veil.App.ViewModels.Dialogs;

/// <summary>A dialog content that ends with a result of type <typeparamref name="TResult"/>.</summary>
/// <typeparam name="TResult">The result; <c>default</c> means the user cancelled.</typeparam>
public abstract class DialogContentViewModel<TResult> : DialogContentViewModel
{
    // Continuations run asynchronously so a click handler never runs the caller's code inline.
    private readonly TaskCompletionSource<TResult?> _completion = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>Gets a task that completes with the result when the dialog is closed (<c>default</c> after <see cref="Cancel"/>).</summary>
    public Task<TResult?> Completion => _completion.Task;

    /// <summary>Gets a value indicating whether the dialog was closed.</summary>
    public bool IsClosed => _completion.Task.IsCompleted;

    /// <summary>Closes the dialog with a result. Only the first call counts.</summary>
    /// <param name="result">The result.</param>
    public void Close(TResult? result) => _completion.TrySetResult(result);

    /// <inheritdoc />
    public override void Cancel() => _completion.TrySetResult(default);
}
