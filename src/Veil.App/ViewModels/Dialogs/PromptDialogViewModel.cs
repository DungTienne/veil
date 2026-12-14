using CommunityToolkit.Mvvm.ComponentModel;

namespace Veil.App.ViewModels.Dialogs;

/// <summary>
/// A dialog that asks for one line of text (the name of a profile). The primary button is off while the text is blank. A
/// validator can reject the text; its message shows under the field and the dialog stays open.
/// </summary>
public sealed partial class PromptDialogViewModel : DialogContentViewModel<string>
{
    private readonly Func<string, Task<string?>>? _validator;
    private bool _isValidating;

    /// <summary>Initializes the dialog.</summary>
    /// <param name="title">The title.</param>
    /// <param name="label">The label of the field.</param>
    /// <param name="initialText">The text the field starts with.</param>
    /// <param name="primaryText">The text of the primary button.</param>
    /// <param name="closeText">The text of the close button.</param>
    /// <param name="validator">
    /// Checks the trimmed text when the user accepts and returns the error message, or null when the text is fine (the dialog then
    /// closes with the text). It may do the work itself (create the profile) as long as it returns null only on success.
    /// </param>
    public PromptDialogViewModel(
        string title,
        string label,
        string initialText,
        string primaryText,
        string closeText,
        Func<string, Task<string?>>? validator = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(title);
        ArgumentNullException.ThrowIfNull(label);
        ArgumentNullException.ThrowIfNull(initialText);
        ArgumentException.ThrowIfNullOrWhiteSpace(primaryText);
        ArgumentException.ThrowIfNullOrWhiteSpace(closeText);

        Title = title;
        Label = label;
        PrimaryText = primaryText;
        CloseText = closeText;
        Text = initialText;
        _validator = validator;
    }

    /// <inheritdoc />
    public override string Title { get; }

    /// <summary>Gets the label of the field.</summary>
    public string Label { get; }

    /// <summary>Gets the text of the primary button.</summary>
    public string PrimaryText { get; }

    /// <summary>Gets the text of the close button.</summary>
    public string CloseText { get; }

    /// <summary>Gets or sets the text of the field; typing clears the error.</summary>
    [ObservableProperty]
    public partial string Text { get; set; }

    /// <summary>Gets the message of the validator, or null.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasError))]
    public partial string? ErrorText { get; private set; }

    /// <summary>Gets a value indicating whether <see cref="ErrorText"/> has text.</summary>
    public bool HasError => ErrorText is not null;

    /// <inheritdoc />
    public override bool CanAccept => !_isValidating && !string.IsNullOrWhiteSpace(Text);

    partial void OnTextChanged(string value)
    {
        ErrorText = null;
        NotifyCanAcceptChanged();
    }

    /// <inheritdoc />
    protected override async Task AcceptAsync()
    {
        if (IsClosed)
        {
            return;
        }

        string text = Text.Trim();
        if (_validator is not null)
        {
            _isValidating = true;
            NotifyCanAcceptChanged();
            try
            {
                string? error = await _validator(text);
                if (error is not null)
                {
                    ErrorText = error;
                    return;
                }
            }
            finally
            {
                _isValidating = false;
                NotifyCanAcceptChanged();
            }
        }

        Close(text);
    }
}
