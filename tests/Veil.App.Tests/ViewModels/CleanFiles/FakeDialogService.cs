using Veil.App.Services;
using Veil.App.ViewModels.Dialogs;

namespace Veil.App.Tests.ViewModels.CleanFiles;

/// <summary>Hand-written dialog fake: records the questions and answers them with a preset value.</summary>
internal sealed class FakeDialogService : IDialogService
{
    /// <summary>Gets or sets the answer given to every question.</summary>
    public bool Answer { get; set; } = true;

    /// <summary>Gets the questions asked, in order (title and message).</summary>
    public List<(string Title, string Message, string Primary, string Close)> Questions { get; } = [];

    /// <inheritdoc />
    public Task<bool> ConfirmAsync(string title, string message, string primaryText, string closeText, CancellationToken ct = default)
    {
        Questions.Add((title, message, primaryText, closeText));
        return Task.FromResult(Answer);
    }

    /// <summary>Gets the contents that were shown, in order.</summary>
    public List<DialogContentViewModel> Shown { get; } = [];

    /// <summary>Gets or sets what the fake does with a content that is shown (for example accept or cancel it); null leaves it open.</summary>
    public Action<DialogContentViewModel>? OnShow { get; set; }

    /// <inheritdoc />
    public Task<TResult?> ShowAsync<TResult>(DialogContentViewModel<TResult> content, CancellationToken ct = default)
    {
        Shown.Add(content);
        OnShow?.Invoke(content);
        return content.Completion;
    }
}
