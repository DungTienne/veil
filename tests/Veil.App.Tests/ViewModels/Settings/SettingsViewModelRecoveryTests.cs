using Veil.App.Resources;
using Xunit;

namespace Veil.App.Tests.ViewModels.Settings;

/// <summary>The "Khôi phục" section of the settings page: the saved password of the recovery keys and the folder of the keys.</summary>
public sealed class SettingsViewModelRecoveryTests : IDisposable
{
    private SettingsHarness? _harness;

    public void Dispose() => _harness?.Dispose();

    private SettingsHarness Create(string? savedPassword = "matkhau-demo")
    {
        _harness = SettingsHarness.Create(savedPassword: savedPassword);
        return _harness;
    }

    [Fact]
    public void New_WithASavedPassword_OffersToForgetIt()
    {
        SettingsHarness harness = Create();

        Assert.True(harness.ViewModel.HasSavedRecoveryPassword);
        Assert.True(harness.ViewModel.ForgetRecoveryPasswordCommand.CanExecute(null));
        Assert.Equal(Strings.Settings_RecoveryPassword_Caption_Text, harness.ViewModel.RecoveryPasswordCaptionText);
    }

    [Fact]
    public void OpenRestore_AsksTheShellForTheRestorePage()
    {
        SettingsHarness harness = Create();

        harness.ViewModel.OpenRestoreCommand.Execute(null);

        Assert.Equal([Veil.App.ViewModels.NavKey.Restore], harness.Navigation.Requests);
    }

    [Fact]
    public void New_WithoutASavedPassword_DisablesForgettingAndSaysNothingIsSaved()
    {
        SettingsHarness harness = Create(savedPassword: null);

        Assert.False(harness.ViewModel.HasSavedRecoveryPassword);
        Assert.False(harness.ViewModel.ForgetRecoveryPasswordCommand.CanExecute(null));
        Assert.Equal(Strings.Settings_RecoveryPassword_CaptionNone_Text, harness.ViewModel.RecoveryPasswordCaptionText);
    }

    [Fact]
    public async Task Forget_AsksFirstAndThenForgetsThePasswordAsync()
    {
        SettingsHarness harness = Create();

        await harness.ViewModel.ForgetRecoveryPasswordCommand.ExecuteAsync(null);

        (string title, string message, string primary, string close) = Assert.Single(harness.Dialogs.Questions);
        Assert.Equal(Strings.Settings_RecoveryPassword_Forget_Title, title);
        Assert.Equal(Strings.Settings_RecoveryPassword_Forget_Message_Text, message);
        Assert.Equal(Strings.Settings_RecoveryPassword_Forget_Primary_Button, primary);
        Assert.Equal(Strings.Settings_RecoveryPassword_Forget_Cancel_Button, close);
        Assert.Null(harness.Secrets.Password);
        Assert.Equal(1, harness.Secrets.ForgetCount);
        Assert.False(harness.ViewModel.HasSavedRecoveryPassword);
        Assert.False(harness.ViewModel.ForgetRecoveryPasswordCommand.CanExecute(null));
        Assert.Equal(Strings.Settings_RecoveryPassword_CaptionNone_Text, harness.ViewModel.RecoveryPasswordCaptionText);
        Assert.False(harness.ViewModel.HasError);
    }

    [Fact]
    public async Task Forget_WhenTheUserSaysNo_KeepsThePasswordAsync()
    {
        SettingsHarness harness = Create();
        harness.Dialogs.Answer = false;

        await harness.ViewModel.ForgetRecoveryPasswordCommand.ExecuteAsync(null);

        Assert.Equal("matkhau-demo", harness.Secrets.Password);
        Assert.Equal(0, harness.Secrets.ForgetCount);
        Assert.True(harness.ViewModel.HasSavedRecoveryPassword);
    }

    [Fact]
    public async Task Forget_WhenTheStoreFails_ShowsAnErrorAndKeepsTheStateAsync()
    {
        SettingsHarness harness = Create();
        harness.Secrets.FailsToForget = true;

        await harness.ViewModel.ForgetRecoveryPasswordCommand.ExecuteAsync(null);

        Assert.True(harness.ViewModel.HasSavedRecoveryPassword);
        Assert.Equal(Strings.Settings_RecoveryPassword_Error_Forget_Text, harness.ViewModel.ErrorText);
    }

    [Fact]
    public void ThePasswordSetOnTheExportScreen_IsFollowedByThePage()
    {
        SettingsHarness harness = Create(savedPassword: null);

        harness.Secrets.Password = "mat-khau-moi";
        harness.Secrets.RaiseChanged();

        Assert.True(harness.ViewModel.HasSavedRecoveryPassword);
        Assert.True(harness.ViewModel.ForgetRecoveryPasswordCommand.CanExecute(null));
    }

    [Fact]
    public void OpenRecoveryKeyFolder_CreatesTheFolderAndOpensIt()
    {
        SettingsHarness harness = Create();
        Assert.False(Directory.Exists(harness.Keys.Folder));

        harness.ViewModel.OpenRecoveryKeyFolderCommand.Execute(null);

        Assert.True(Directory.Exists(harness.Keys.Folder));
        Assert.Equal([harness.Keys.Folder], harness.Shell.OpenedFolders);
        Assert.False(harness.ViewModel.HasError);
    }

    [Fact]
    public void Dispose_StopsFollowingThePasswordStore()
    {
        SettingsHarness harness = Create(savedPassword: null);
        harness.ViewModel.Dispose();

        harness.Secrets.Password = "mat-khau-moi";
        harness.Secrets.RaiseChanged();

        Assert.False(harness.ViewModel.HasSavedRecoveryPassword);
    }
}
