using Veil.App.Resources;
using Veil.App.ViewModels.Restore;
using Veil.Core.Restoration;
using Xunit;

namespace Veil.App.Tests.ViewModels.Restore;

/// <summary>The panel of recovery keys on the restore page: list, open with the saved password, ask for a password, import, export, delete.</summary>
public sealed class RestoreViewModelKeysTests : IDisposable
{
    private const string OtherPassword = "mat-khau-may-khac-2";

    private RestoreHarness? _harness;

    public void Dispose() => _harness?.Dispose();

    private RestoreHarness Create(string? savedPassword = RestoreHarness.Password)
    {
        _harness = RestoreHarness.Create(savedPassword);
        return _harness;
    }

    [Fact]
    public async Task Initialize_WithNoKeys_ShowsTheEmptyStateAsync()
    {
        RestoreHarness harness = Create();

        await harness.InitializeAsync();

        Assert.True(harness.ViewModel.ShowEmptyState);
        Assert.False(harness.ViewModel.ShowMain);
        Assert.Empty(harness.ViewModel.Keys);
        Assert.Null(harness.ViewModel.SelectedKey);
    }

    [Fact]
    public async Task OnShown_TheFirstTime_StartsThePageAsync()
    {
        RestoreHarness harness = Create();
        await harness.SaveKeyAsync(RestoreHarness.NewerTime, RestoreHarness.Password, ("[SĐT_001]", "0912345678"));

        await harness.ViewModel.OnShownAsync().WaitAsync(TimeSpan.FromSeconds(60), TestContext.Current.CancellationToken);

        Assert.Single(harness.ViewModel.Keys);
        Assert.True(harness.ViewModel.SelectedKey!.IsOpen);
    }

    [Fact]
    public async Task OnShown_AgainAfterAnExportSavedAKey_ListsTheNewKeyAsync()
    {
        RestoreHarness harness = Create();
        await harness.InitializeAsync();
        await harness.ViewModel.OnShownAsync();
        Assert.True(harness.ViewModel.ShowEmptyState);

        // The export screen saved a key while this page was cached by the shell.
        RecoveryKey saved = await harness.SaveKeyAsync(RestoreHarness.NewerTime, RestoreHarness.Password, ("[SĐT_001]", "0912345678"));
        await harness.ViewModel.OnShownAsync().WaitAsync(TimeSpan.FromSeconds(60), TestContext.Current.CancellationToken);

        Assert.False(harness.ViewModel.ShowEmptyState);
        RestoreKeyViewModel key = Assert.Single(harness.ViewModel.Keys);
        Assert.Equal(saved.Id, key.Id);
        Assert.True(key.IsOpen);
        Assert.Same(key, harness.ViewModel.SelectedKey);
    }

    [Fact]
    public async Task OnShown_Again_KeepsTheKeyTheUserChoseAsync()
    {
        RestoreHarness harness = Create();
        RecoveryKey older = await harness.SaveKeyAsync(RestoreHarness.OlderTime, RestoreHarness.Password, ("[SĐT_001]", "0900000001"));
        await harness.SaveKeyAsync(RestoreHarness.NewerTime, RestoreHarness.Password, ("[SĐT_001]", "0912345678"));
        await harness.ViewModel.OnShownAsync();
        harness.ViewModel.SelectKeyCommand.Execute(harness.ViewModel.Keys.Single(key => key.Id == older.Id));

        await harness.ViewModel.OnShownAsync().WaitAsync(TimeSpan.FromSeconds(60), TestContext.Current.CancellationToken);

        Assert.Equal(2, harness.ViewModel.Keys.Count);
        Assert.Equal(older.Id, harness.ViewModel.SelectedKey!.Id);
    }

    [Fact]
    public async Task EmptyState_GoToCleanFiles_AsksTheShellForThePageAsync()
    {
        RestoreHarness harness = Create();
        await harness.InitializeAsync();

        harness.ViewModel.GoToCleanFilesCommand.Execute(null);

        Assert.Equal([Veil.App.ViewModels.NavKey.CleanFiles], harness.Navigation.Requests);
    }

    [Fact]
    public async Task Initialize_WithTheSavedPassword_OpensTheKeysAndSelectsTheNewestAsync()
    {
        RestoreHarness harness = Create();
        await harness.SaveKeyAsync(RestoreHarness.OlderTime, RestoreHarness.Password, ("[SĐT_001]", "0900000001"));
        RecoveryKey newer = await harness.SaveKeyAsync(RestoreHarness.NewerTime, RestoreHarness.Password, ("[SĐT_001]", "0912345678"), ("[EMAIL_001]", "an@example.com"));

        await harness.InitializeAsync();

        RestoreViewModel viewModel = harness.ViewModel;
        Assert.False(viewModel.ShowEmptyState);
        Assert.Equal(2, viewModel.Keys.Count);
        Assert.All(viewModel.Keys, key => Assert.True(key.IsOpen));
        Assert.Equal(newer.Id, viewModel.Keys[0].Id);
        Assert.Same(viewModel.Keys[0], viewModel.SelectedKey);
        Assert.True(viewModel.Keys[0].IsSelected);
        Assert.False(viewModel.IsPrompting);
        Assert.Equal("Lô 21/12/2026 14:32", viewModel.Keys[0].Title);
        Assert.Equal("2 mã · 2 file", viewModel.Keys[0].DetailText);
        Assert.StartsWith("Nguồn: khach-hang.xlsx, hop-dong.docx", viewModel.Keys[0].SourceText, StringComparison.Ordinal);
        Assert.True(viewModel.HasSavedPassword);
    }

    [Fact]
    public async Task Initialize_WithoutASavedPassword_LocksTheKeysAndAsksForTheNewestAsync()
    {
        RestoreHarness harness = Create(savedPassword: null);
        await harness.SaveKeyAsync(RestoreHarness.OlderTime, RestoreHarness.Password, ("[SĐT_001]", "0900000001"));
        RecoveryKey newer = await harness.SaveKeyAsync(RestoreHarness.NewerTime, RestoreHarness.Password, ("[SĐT_001]", "0912345678"));

        await harness.InitializeAsync();

        RestoreViewModel viewModel = harness.ViewModel;
        Assert.All(viewModel.Keys, key => Assert.True(key.IsLocked));
        Assert.True(viewModel.IsPrompting);
        Assert.Equal(newer.Id, viewModel.PromptKey!.Id);
        Assert.Contains("Lô 21/12/2026 14:32", viewModel.PromptTitle, StringComparison.Ordinal);
        Assert.False(viewModel.UnlockCommand.CanExecute(null));
        Assert.False(viewModel.HasSavedPassword);
    }

    [Fact]
    public async Task Initialize_WithAKeyOfAnotherPassword_LeavesThatKeyLockedAsync()
    {
        RestoreHarness harness = Create();
        await harness.SaveKeyAsync(RestoreHarness.OlderTime, OtherPassword, ("[SĐT_001]", "0900000001"));
        await harness.SaveKeyAsync(RestoreHarness.NewerTime, RestoreHarness.Password, ("[SĐT_001]", "0912345678"));

        await harness.InitializeAsync();

        Assert.True(harness.ViewModel.Keys[0].IsOpen);
        Assert.True(harness.ViewModel.Keys[1].IsLocked);
        Assert.Same(harness.ViewModel.Keys[0], harness.ViewModel.SelectedKey);
        Assert.False(harness.ViewModel.IsPrompting);
    }

    [Fact]
    public async Task SelectKey_ALockedKey_ShowsThePasswordPromptAsync()
    {
        RestoreHarness harness = Create();
        await harness.SaveKeyAsync(RestoreHarness.OlderTime, OtherPassword, ("[SĐT_001]", "0900000001"));
        await harness.SaveKeyAsync(RestoreHarness.NewerTime, RestoreHarness.Password, ("[SĐT_001]", "0912345678"));
        await harness.InitializeAsync();
        RestoreKeyViewModel locked = harness.ViewModel.Keys[1];

        harness.ViewModel.SelectKeyCommand.Execute(locked);

        Assert.Same(locked, harness.ViewModel.SelectedKey);
        Assert.Same(locked, harness.ViewModel.PromptKey);
        Assert.False(harness.ViewModel.RestoreCommand.CanExecute(null));
    }

    [Fact]
    public async Task Unlock_WithAWrongPassword_ShowsAnErrorAndKeepsTheKeyLockedAsync()
    {
        RestoreHarness harness = Create(savedPassword: null);
        await harness.SaveKeyAsync(RestoreHarness.NewerTime, RestoreHarness.Password, ("[SĐT_001]", "0912345678"));
        await harness.InitializeAsync();
        harness.ViewModel.PromptPassword = "sai-mat-khau";

        await harness.ViewModel.UnlockCommand.ExecuteAsync(null);

        Assert.True(harness.ViewModel.Keys[0].IsLocked);
        Assert.True(harness.ViewModel.HasPromptError);
        Assert.Equal(Strings.Restore_Key_Error_WrongPassword_Text, harness.ViewModel.PromptError);
        Assert.True(harness.ViewModel.IsPrompting);
        Assert.Null(harness.Secrets.Password);
    }

    [Fact]
    public async Task Unlock_WithTheRightPassword_OpensTheKeyAndSavesThePasswordWhenRememberedAsync()
    {
        RestoreHarness harness = Create(savedPassword: null);
        await harness.SaveKeyAsync(RestoreHarness.OlderTime, RestoreHarness.Password, ("[SĐT_001]", "0900000001"));
        RecoveryKey newer = await harness.SaveKeyAsync(RestoreHarness.NewerTime, RestoreHarness.Password, ("[SĐT_001]", "0912345678"));
        await harness.InitializeAsync();
        harness.ViewModel.PromptPassword = RestoreHarness.Password;

        await harness.ViewModel.UnlockCommand.ExecuteAsync(null);

        RestoreViewModel viewModel = harness.ViewModel;
        Assert.True(viewModel.RememberPassword);
        Assert.Equal(RestoreHarness.Password, harness.Secrets.Password);
        Assert.Equal(1, harness.Secrets.SaveCount);
        Assert.False(viewModel.IsPrompting);
        Assert.Equal(string.Empty, viewModel.PromptPassword);
        Assert.Equal(newer.Id, viewModel.SelectedKey!.Id);
        Assert.True(viewModel.SelectedKey.IsOpen);
        Assert.True(viewModel.HasSavedPassword);

        // The password that worked is tried quietly on the other locked keys.
        Assert.All(viewModel.Keys, key => Assert.True(key.IsOpen));
    }

    [Fact]
    public async Task Unlock_WhenNotRemembered_DoesNotSaveThePasswordAsync()
    {
        RestoreHarness harness = Create(savedPassword: null);
        await harness.SaveKeyAsync(RestoreHarness.NewerTime, RestoreHarness.Password, ("[SĐT_001]", "0912345678"));
        await harness.InitializeAsync();
        harness.ViewModel.RememberPassword = false;
        harness.ViewModel.PromptPassword = RestoreHarness.Password;

        await harness.ViewModel.UnlockCommand.ExecuteAsync(null);

        Assert.True(harness.ViewModel.Keys[0].IsOpen);
        Assert.Null(harness.Secrets.Password);
        Assert.Equal(0, harness.Secrets.SaveCount);
    }

    [Fact]
    public async Task Unlock_WhenTheStoreCannotSaveThePassword_StillOpensTheKeyAndTellsAsync()
    {
        RestoreHarness harness = Create(savedPassword: null);
        await harness.SaveKeyAsync(RestoreHarness.NewerTime, RestoreHarness.Password, ("[SĐT_001]", "0912345678"));
        await harness.InitializeAsync();
        harness.Secrets.FailsToSave = true;
        harness.ViewModel.PromptPassword = RestoreHarness.Password;

        await harness.ViewModel.UnlockCommand.ExecuteAsync(null);

        Assert.True(harness.ViewModel.Keys[0].IsOpen);
        Assert.True(harness.ViewModel.IsKeyNoticeError);
        Assert.Equal(Strings.Restore_Key_Password_SaveFailed_Text, harness.ViewModel.KeyNotice);
    }

    [Fact]
    public async Task CancelUnlock_GoesBackToAKeyThatIsOpenAsync()
    {
        RestoreHarness harness = Create();
        await harness.SaveKeyAsync(RestoreHarness.OlderTime, RestoreHarness.Password, ("[SĐT_001]", "0900000001"));
        await harness.SaveKeyAsync(RestoreHarness.NewerTime, OtherPassword, ("[SĐT_001]", "0912345678"));
        await harness.InitializeAsync();

        // The key that is open is chosen first; choosing the locked one asks for its password, and Cancel falls back to the open key.
        Assert.False(harness.ViewModel.IsPrompting);
        harness.ViewModel.SelectKeyCommand.Execute(harness.ViewModel.Keys[0]);
        Assert.True(harness.ViewModel.IsPrompting);
        harness.ViewModel.CancelUnlockCommand.Execute(null);

        Assert.False(harness.ViewModel.IsPrompting);
        Assert.True(harness.ViewModel.SelectedKey!.IsOpen);
    }

    [Fact]
    public async Task Export_ThenImport_MovesAKeyToAnotherStoreAsync()
    {
        RestoreHarness harness = Create();
        RecoveryKey key = await harness.SaveKeyAsync(RestoreHarness.NewerTime, RestoreHarness.Password, ("[SĐT_001]", "0912345678"));
        await harness.InitializeAsync();
        string exported = Path.Combine(harness.Root, "mang-di.veilkey");
        harness.Picker.RecoveryKeySavePath = exported;

        await harness.ViewModel.ExportKeyCommand.ExecuteAsync(harness.ViewModel.Keys[0]);

        Assert.True(File.Exists(exported));
        (string suggestedName, string? initialFolder) = Assert.Single(harness.Picker.SavePrompts);
        Assert.Equal("Veil-20261221-1432.veilkey", suggestedName);
        Assert.Null(initialFolder);
        Assert.False(harness.ViewModel.IsKeyNoticeError);
        Assert.Contains("mang-di.veilkey", harness.ViewModel.KeyNotice, StringComparison.Ordinal);

        // Import into a second page with its own store: the key arrives locked unless the password is the saved one.
        using RestoreHarness other = RestoreHarness.Create(savedPassword: null);
        other.Picker.RecoveryKeyOpenPath = exported;
        await other.InitializeAsync();
        Assert.True(other.ViewModel.ShowEmptyState);

        await other.ViewModel.ImportKeyCommand.ExecuteAsync(null);

        Assert.False(other.ViewModel.ShowEmptyState);
        RestoreKeyViewModel imported = Assert.Single(other.ViewModel.Keys);
        Assert.Equal(key.Id, imported.Id);
        Assert.True(imported.IsLocked);
        Assert.Same(imported, other.ViewModel.PromptKey);
        Assert.Equal(Strings.Restore_Key_Imported_Text, other.ViewModel.KeyNotice);

        other.ViewModel.PromptPassword = RestoreHarness.Password;
        await other.ViewModel.UnlockCommand.ExecuteAsync(null);
        Assert.True(imported.IsOpen);
    }

    [Fact]
    public async Task Import_AKeyThatIsListedAlready_SaysSoAsync()
    {
        RestoreHarness harness = Create();
        await harness.SaveKeyAsync(RestoreHarness.NewerTime, RestoreHarness.Password, ("[SĐT_001]", "0912345678"));
        await harness.InitializeAsync();
        string exported = Path.Combine(harness.Root, "ban-sao.veilkey");
        harness.Picker.RecoveryKeySavePath = exported;
        await harness.ViewModel.ExportKeyCommand.ExecuteAsync(harness.ViewModel.Keys[0]);
        harness.Picker.RecoveryKeyOpenPath = exported;

        await harness.ViewModel.ImportKeyCommand.ExecuteAsync(null);

        Assert.Single(harness.ViewModel.Keys);
        Assert.True(harness.ViewModel.IsKeyNoticeError);
        Assert.Equal(Strings.Restore_Key_Error_AlreadyExists_Text, harness.ViewModel.KeyNotice);
    }

    [Fact]
    public async Task Import_AFileThatIsNotAKey_SaysItIsDamagedAsync()
    {
        RestoreHarness harness = Create();
        await harness.InitializeAsync();
        string junk = Path.Combine(harness.Root, "khong-phai-khoa.veilkey");
        await File.WriteAllTextAsync(junk, "not a key", TestContext.Current.CancellationToken);
        harness.Picker.RecoveryKeyOpenPath = junk;

        await harness.ViewModel.ImportKeyCommand.ExecuteAsync(null);

        Assert.True(harness.ViewModel.ShowEmptyState);
        Assert.True(harness.ViewModel.IsKeyNoticeError);
        Assert.Equal(Strings.Restore_Key_Error_Corrupted_Text, harness.ViewModel.KeyNotice);
    }

    [Fact]
    public async Task Import_WhenThePickerIsCancelled_ChangesNothingAsync()
    {
        RestoreHarness harness = Create();
        await harness.InitializeAsync();
        harness.Picker.RecoveryKeyOpenPath = null;

        await harness.ViewModel.ImportKeyCommand.ExecuteAsync(null);

        Assert.True(harness.ViewModel.ShowEmptyState);
        Assert.False(harness.ViewModel.HasKeyNotice);
    }

    [Fact]
    public async Task Export_OverAFileThatExists_NeverReplacesItAsync()
    {
        RestoreHarness harness = Create();
        await harness.SaveKeyAsync(RestoreHarness.NewerTime, RestoreHarness.Password, ("[SĐT_001]", "0912345678"));
        await harness.InitializeAsync();
        string target = Path.Combine(harness.Root, "da-co.veilkey");
        await File.WriteAllTextAsync(target, "keep me", TestContext.Current.CancellationToken);
        harness.Picker.RecoveryKeySavePath = target;

        await harness.ViewModel.ExportKeyCommand.ExecuteAsync(harness.ViewModel.Keys[0]);

        Assert.Equal("keep me", await File.ReadAllTextAsync(target, TestContext.Current.CancellationToken));
        Assert.True(harness.ViewModel.IsKeyNoticeError);
        Assert.Equal(Strings.Restore_Key_Error_DestinationExists_Text, harness.ViewModel.KeyNotice);
    }

    [Fact]
    public async Task Delete_AfterTheUserConfirms_RemovesTheKeyAsync()
    {
        RestoreHarness harness = Create();
        RecoveryKey older = await harness.SaveKeyAsync(RestoreHarness.OlderTime, RestoreHarness.Password, ("[SĐT_001]", "0900000001"));
        await harness.SaveKeyAsync(RestoreHarness.NewerTime, RestoreHarness.Password, ("[SĐT_001]", "0912345678"));
        await harness.InitializeAsync();
        RestoreKeyViewModel newest = harness.ViewModel.Keys[0];

        await harness.ViewModel.DeleteKeyCommand.ExecuteAsync(newest);

        (string title, string message, string primary, _) = Assert.Single(harness.Dialogs.Questions);
        Assert.Equal("Xóa khóa \"Lô 21/12/2026 14:32\"?", title);
        Assert.Contains("2 file đã làm sạch", message, StringComparison.Ordinal);
        Assert.Equal(Strings.Restore_Key_Delete_Primary_Button, primary);
        RestoreKeyViewModel left = Assert.Single(harness.ViewModel.Keys);
        Assert.Equal(older.Id, left.Id);
        Assert.Same(left, harness.ViewModel.SelectedKey);
        Assert.Equal(Strings.Restore_Key_Deleted_Text, harness.ViewModel.KeyNotice);
        Assert.False(File.Exists(Path.Combine(harness.Keys.Folder, newest.Id.ToString("D") + ".veilkey")));
    }

    [Fact]
    public async Task Delete_WhenTheUserSaysNo_KeepsTheKeyAsync()
    {
        RestoreHarness harness = Create();
        await harness.SaveKeyAsync(RestoreHarness.NewerTime, RestoreHarness.Password, ("[SĐT_001]", "0912345678"));
        await harness.InitializeAsync();
        harness.Dialogs.Answer = false;

        await harness.ViewModel.DeleteKeyCommand.ExecuteAsync(harness.ViewModel.Keys[0]);

        Assert.Single(harness.ViewModel.Keys);
        Assert.Single(Directory.GetFiles(harness.Keys.Folder, "*.veilkey"));
    }

    [Fact]
    public async Task Delete_TheLastKey_ShowsTheEmptyStateAsync()
    {
        RestoreHarness harness = Create();
        await harness.SaveKeyAsync(RestoreHarness.NewerTime, RestoreHarness.Password, ("[SĐT_001]", "0912345678"));
        await harness.InitializeAsync();

        await harness.ViewModel.DeleteKeyCommand.ExecuteAsync(harness.ViewModel.Keys[0]);

        Assert.True(harness.ViewModel.ShowEmptyState);
        Assert.Null(harness.ViewModel.SelectedKey);
    }

    [Fact]
    public async Task Initialize_WithAFileThatIsNotAKey_ListsItAsUnreadableAsync()
    {
        RestoreHarness harness = Create();
        await harness.SaveKeyAsync(RestoreHarness.NewerTime, RestoreHarness.Password, ("[SĐT_001]", "0912345678"));
        Directory.CreateDirectory(harness.Keys.Folder);
        await File.WriteAllTextAsync(Path.Combine(harness.Keys.Folder, "hong.veilkey"), "garbage", TestContext.Current.CancellationToken);

        await harness.InitializeAsync();

        Assert.Single(harness.ViewModel.Keys);
        Assert.True(harness.ViewModel.HasBrokenKeys);
        string broken = Assert.Single(harness.ViewModel.BrokenKeys);
        Assert.StartsWith("hong.veilkey", broken, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ReadingAKey_NeverLogsOrPrintsTheValuesAsync()
    {
        RestoreHarness harness = Create();
        await harness.SaveKeyAsync(RestoreHarness.NewerTime, RestoreHarness.Password, ("[SĐT_001]", "0912345678"));
        await harness.InitializeAsync();

        RestoreKeyViewModel key = harness.ViewModel.Keys[0];

        Assert.DoesNotContain("0912345678", key.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain(RestoreHarness.Password, key.ToString(), StringComparison.Ordinal);
    }
}
