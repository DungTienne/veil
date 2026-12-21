using Veil.App.Resources;
using Veil.App.ViewModels.Dialogs;
using Xunit;

namespace Veil.App.Tests.ViewModels.Dialogs;

public sealed class RecoveryPasswordDialogViewModelTests
{
    private const string Good = "matkhau-demo";

    private static RecoveryPasswordDialogViewModel Create(bool isChange = false, Func<string, Task<bool>>? save = null) =>
        new(isChange, save ?? (_ => Task.FromResult(true)));

    [Fact]
    public void New_ShowsTheTitleOfSettingOrChanging()
    {
        Assert.Equal(Strings.Recovery_Password_Set_Title, Create().Title);
        Assert.Equal(Strings.Recovery_Password_Change_Title, Create(isChange: true).Title);
        Assert.True(Create(isChange: true).IsChange);
        Assert.False(Create().IsChange);
    }

    [Fact]
    public void New_AcceptsNothingYetAndShowsNoError()
    {
        RecoveryPasswordDialogViewModel dialog = Create();

        Assert.False(dialog.CanAccept);
        Assert.False(dialog.AcceptCommand.CanExecute(null));
        Assert.Null(dialog.ValidationText);
        Assert.False(dialog.HasValidationText);
        Assert.False(dialog.IsRevealed);
    }

    [Theory]
    [InlineData("a")]
    [InlineData("1234567")]
    public void ShortPassword_ShowsTheMinimumAndCannotBeAccepted(string password)
    {
        RecoveryPasswordDialogViewModel dialog = Create();

        dialog.Password = password;
        dialog.ConfirmPassword = password;

        Assert.Equal(Strings.Recovery_Password_Error_TooShort_Text, dialog.ValidationText);
        Assert.True(dialog.HasValidationText);
        Assert.False(dialog.CanAccept);
    }

    [Fact]
    public void EightCharacters_IsLongEnough()
    {
        RecoveryPasswordDialogViewModel dialog = Create();

        dialog.Password = "12345678";
        dialog.ConfirmPassword = "12345678";

        Assert.Null(dialog.ValidationText);
        Assert.True(dialog.CanAccept);
    }

    [Fact]
    public void MismatchedConfirmation_ShowsTheMismatchAndCannotBeAccepted()
    {
        RecoveryPasswordDialogViewModel dialog = Create();

        dialog.Password = Good;
        dialog.ConfirmPassword = Good + "x";

        Assert.Equal(Strings.Recovery_Password_Error_Mismatch_Text, dialog.ValidationText);
        Assert.False(dialog.CanAccept);
    }

    [Fact]
    public void ConfirmationNotTypedYet_ShowsNoMismatchButCannotBeAccepted()
    {
        RecoveryPasswordDialogViewModel dialog = Create();

        dialog.Password = Good;

        Assert.Null(dialog.ValidationText);
        Assert.False(dialog.CanAccept);
    }

    [Fact]
    public void Confirmation_IsCaseSensitive()
    {
        RecoveryPasswordDialogViewModel dialog = Create();

        dialog.Password = "Matkhau-demo";
        dialog.ConfirmPassword = "matkhau-demo";

        Assert.False(dialog.CanAccept);
        Assert.Equal(Strings.Recovery_Password_Error_Mismatch_Text, dialog.ValidationText);
    }

    [Fact]
    public void Password_IsNotTrimmed()
    {
        RecoveryPasswordDialogViewModel dialog = Create();

        dialog.Password = "  abcdef  ";
        dialog.ConfirmPassword = "  abcdef  ";

        Assert.True(dialog.CanAccept);
    }

    [Fact]
    public void ValidInput_RaisesCanExecuteChanged()
    {
        RecoveryPasswordDialogViewModel dialog = Create();
        var changed = 0;
        dialog.AcceptCommand.CanExecuteChanged += (_, _) => changed++;

        dialog.Password = Good;
        dialog.ConfirmPassword = Good;

        Assert.True(changed > 0);
        Assert.True(dialog.AcceptCommand.CanExecute(null));
    }

    [Fact]
    public async Task Accept_SavesThePasswordAndClosesWithTrueAsync()
    {
        string? saved = null;
        RecoveryPasswordDialogViewModel dialog = Create(save: password =>
        {
            saved = password;
            return Task.FromResult(true);
        });
        dialog.Password = Good;
        dialog.ConfirmPassword = Good;

        await dialog.AcceptCommand.ExecuteAsync(null);

        Assert.Equal(Good, saved);
        Assert.True(dialog.IsClosed);
        Assert.True(await dialog.Completion);
        Assert.Equal(string.Empty, dialog.Password);
        Assert.Equal(string.Empty, dialog.ConfirmPassword);
    }

    [Fact]
    public async Task Accept_InvalidInput_DoesNotSaveAsync()
    {
        var calls = 0;
        RecoveryPasswordDialogViewModel dialog = Create(save: _ =>
        {
            calls++;
            return Task.FromResult(true);
        });
        dialog.Password = "short";
        dialog.ConfirmPassword = "short";

        await dialog.AcceptCommand.ExecuteAsync(null);

        Assert.Equal(0, calls);
        Assert.False(dialog.IsClosed);
    }

    [Fact]
    public async Task Accept_WhenTheSaveFails_StaysOpenAndShowsTheErrorUntilTheNextEditAsync()
    {
        RecoveryPasswordDialogViewModel dialog = Create(save: _ => Task.FromResult(false));
        dialog.Password = Good;
        dialog.ConfirmPassword = Good;

        await dialog.AcceptCommand.ExecuteAsync(null);

        Assert.False(dialog.IsClosed);
        Assert.True(dialog.HasSaveError);
        Assert.Equal(Strings.Recovery_Password_Error_SaveFailed_Text, dialog.SaveError);
        Assert.Equal(Good, dialog.Password);
        Assert.True(dialog.CanAccept);

        dialog.ConfirmPassword = Good + "!";

        Assert.False(dialog.HasSaveError);
    }

    [Fact]
    public async Task Accept_WhileSaving_CannotBeAcceptedAgainAsync()
    {
        var release = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var calls = 0;
        RecoveryPasswordDialogViewModel dialog = Create(save: _ =>
        {
            calls++;
            return release.Task;
        });
        dialog.Password = Good;
        dialog.ConfirmPassword = Good;

        Task first = dialog.AcceptCommand.ExecuteAsync(null);
        Assert.False(dialog.CanAccept);
        await dialog.AcceptCommand.ExecuteAsync(null);
        release.SetResult(true);
        await first;

        Assert.Equal(1, calls);
        Assert.True(await dialog.Completion);
    }

    [Fact]
    public async Task Cancel_ClosesWithoutSavingAsync()
    {
        var calls = 0;
        RecoveryPasswordDialogViewModel dialog = Create(save: _ =>
        {
            calls++;
            return Task.FromResult(true);
        });
        dialog.Password = Good;
        dialog.ConfirmPassword = Good;

        dialog.CancelCommand.Execute(null);

        Assert.True(dialog.IsClosed);
        Assert.False(await dialog.Completion);
        Assert.Equal(0, calls);
    }

    [Fact]
    public void ToggleReveal_SwitchesTheEyeAndItsLabel()
    {
        RecoveryPasswordDialogViewModel dialog = Create();
        Assert.Equal(Strings.Recovery_Password_Show_Label, dialog.RevealLabel);

        dialog.ToggleRevealCommand.Execute(null);

        Assert.True(dialog.IsRevealed);
        Assert.Equal(Strings.Recovery_Password_Hide_Label, dialog.RevealLabel);

        dialog.ToggleRevealCommand.Execute(null);

        Assert.False(dialog.IsRevealed);
    }

    [Fact]
    public void ToString_DoesNotContainThePassword()
    {
        RecoveryPasswordDialogViewModel dialog = Create();
        dialog.Password = Good;
        dialog.ConfirmPassword = Good;

        Assert.DoesNotContain(Good, dialog.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void New_NullSave_Throws() =>
        Assert.Throws<ArgumentNullException>(() => new RecoveryPasswordDialogViewModel(false, null!));
}
