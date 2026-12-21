using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Veil.App.Resources;

namespace Veil.App.ViewModels.Dialogs;

/// <summary>
/// The dialog that sets the password of the recovery keys (plan 24, ADR-019): the password is typed twice, masked (with an eye to
/// show it), must have at least <see cref="MinLength"/> characters and must match. The primary button saves the password through
/// the callback and closes the dialog only when the callback succeeds; a failure stays under the fields. The result is true when
/// the password was saved. The password is never logged and never part of a <c>ToString</c>.
/// </summary>
public sealed partial class RecoveryPasswordDialogViewModel : DialogContentViewModel<bool>
{
    /// <summary>The fewest characters a password has.</summary>
    public const int MinLength = 8;

    private readonly Func<string, Task<bool>> _save;
    private bool _isSaving;

    /// <summary>Initializes the dialog.</summary>
    /// <param name="isChange">Whether a password is saved already (the title says "change" and a note tells that old keys keep the old password).</param>
    /// <param name="save">Saves the password and returns true on success.</param>
    public RecoveryPasswordDialogViewModel(bool isChange, Func<string, Task<bool>> save)
    {
        ArgumentNullException.ThrowIfNull(save);

        IsChange = isChange;
        _save = save;
        Title = isChange ? Strings.Recovery_Password_Change_Title : Strings.Recovery_Password_Set_Title;
    }

    /// <inheritdoc />
    public override string Title { get; }

    /// <summary>Gets a value indicating whether a password is saved already, so this dialog changes it.</summary>
    public bool IsChange { get; }

    /// <summary>Gets or sets the password.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ValidationText), nameof(HasValidationText), nameof(IsValid))]
    public partial string Password { get; set; } = string.Empty;

    /// <summary>Gets or sets the password typed a second time.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ValidationText), nameof(HasValidationText), nameof(IsValid))]
    public partial string ConfirmPassword { get; set; } = string.Empty;

    /// <summary>Gets or sets a value indicating whether the characters of the password are shown.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(RevealLabel))]
    public partial bool IsRevealed { get; set; }

    /// <summary>Gets the accessible name and tooltip of the eye button.</summary>
    public string RevealLabel => IsRevealed ? Strings.Recovery_Password_Hide_Label : Strings.Recovery_Password_Show_Label;

    /// <summary>Gets the message of the failed save, or null.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSaveError))]
    public partial string? SaveError { get; private set; }

    /// <summary>Gets a value indicating whether <see cref="SaveError"/> has text.</summary>
    public bool HasSaveError => SaveError is not null;

    /// <summary>
    /// Gets what is wrong with the typed passwords: too short (once something is typed) or not the same (once the second one is
    /// typed); null when nothing is wrong yet.
    /// </summary>
    public string? ValidationText
    {
        get
        {
            if (Password.Length > 0 && Password.Length < MinLength)
            {
                return Strings.Recovery_Password_Error_TooShort_Text;
            }

            return ConfirmPassword.Length > 0 && !string.Equals(Password, ConfirmPassword, StringComparison.Ordinal)
                ? Strings.Recovery_Password_Error_Mismatch_Text
                : null;
        }
    }

    /// <summary>Gets a value indicating whether <see cref="ValidationText"/> has text.</summary>
    public bool HasValidationText => ValidationText is not null;

    /// <summary>Gets a value indicating whether the password is long enough and typed twice the same.</summary>
    public bool IsValid => Password.Length >= MinLength && string.Equals(Password, ConfirmPassword, StringComparison.Ordinal);

    /// <inheritdoc />
    public override bool CanAccept => IsValid && !_isSaving;

    [RelayCommand]
    private void ToggleReveal() => IsRevealed = !IsRevealed;

    partial void OnPasswordChanged(string value) => OnTextChanged();

    partial void OnConfirmPasswordChanged(string value) => OnTextChanged();

    private void OnTextChanged()
    {
        SaveError = null;
        NotifyCanAcceptChanged();
    }

    /// <inheritdoc />
    protected override async Task AcceptAsync()
    {
        if (IsClosed || !CanAccept)
        {
            return;
        }

        _isSaving = true;
        NotifyCanAcceptChanged();
        bool saved;
        try
        {
            saved = await _save(Password);
        }
        finally
        {
            _isSaving = false;
            NotifyCanAcceptChanged();
        }

        if (!saved)
        {
            SaveError = Strings.Recovery_Password_Error_SaveFailed_Text;
            return;
        }

        // The texts are not kept once the password is saved.
        Password = string.Empty;
        ConfirmPassword = string.Empty;
        Close(true);
    }
}
