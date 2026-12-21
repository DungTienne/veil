using Veil.App.Resources;
using Veil.App.Tests.ViewModels.CleanFiles;
using Veil.App.ViewModels.Dialogs;
using Veil.App.ViewModels.Export;
using Veil.Core.Pipeline;
using Veil.Core.Profiles;
using Veil.Core.Restoration;
using Xunit;

namespace Veil.App.Tests.ViewModels.Export;

/// <summary>"Allow restore" on the export screen (plan 24): the switch, the password, the key saved after the export, and the instruction for the AI.</summary>
public sealed class ExportViewModelRecoveryTests : IDisposable
{
    private const string Password = "matkhau-demo";

    private static readonly DateTimeOffset _keyTime = new(2026, 12, 21, 14, 32, 0, TimeSpan.Zero);

    private ExportHarness? _harness;

    public void Dispose() => _harness?.Dispose();

    private async Task<ExportHarness> CreateAsync(bool recovery = true, string? savedPassword = Password, ExportRunner? runner = null)
    {
        _harness = await ExportHarness.CreateAsync(
            settings: AppSettings.Default with { ExportRecoveryEnabled = recovery },
            runner: runner,
            savedPassword: savedPassword);
        return _harness;
    }

    private static RecoveryKey KeyOf(ExportRequest request) =>
        new(
            Guid.NewGuid(),
            _keyTime,
            [.. request.Items.Select(item => Path.GetFileName(item.File.Path))],
            new Dictionary<string, RecoveryEntry>(StringComparer.Ordinal)
            {
                ["[SĐT_001]"] = new("0912345678"),
                ["[EMAIL_001]"] = new("an@example.com"),
            });

    // An export that writes every file and hands back a key, the way ApplyService does with EnableRecovery.
    private static async Task<ExportResult> SucceedWithKeyAsync(ExportRequest request, IProgress<ExportProgress> progress, CancellationToken ct)
    {
        ExportResult result = await ExportTestData.Succeed(request, progress, ct);
        return result with { RecoveryKey = KeyOf(request) };
    }

    // Answers the password dialog like a user who types the two passwords and presses the primary button.
    private static void TypePassword(FakeDialogService dialogs, string first, string second)
    {
        dialogs.OnShow = content =>
        {
            var dialog = (RecoveryPasswordDialogViewModel)content;
            dialog.Password = first;
            dialog.ConfirmPassword = second;
            _ = dialog.AcceptCommand.ExecuteAsync(null);
        };
    }

    [Fact]
    public async Task Create_RecoveryIsOffByDefault_AndNeedsNoPasswordAsync()
    {
        _harness = await ExportHarness.CreateAsync();
        ExportViewModel export = _harness.ViewModel;

        Assert.False(export.RecoveryEnabled);
        Assert.False(export.NeedsRecoveryPassword);
        Assert.True(export.StartCommand.CanExecute(null));
    }

    [Fact]
    public async Task Create_ShowsTheSavedSwitchAndTheStateOfThePasswordAsync()
    {
        ExportHarness harness = await CreateAsync(recovery: true, savedPassword: null);
        ExportViewModel export = harness.ViewModel;

        Assert.True(export.RecoveryEnabled);
        Assert.False(export.IsRecoveryPasswordSaved);
        Assert.True(export.NeedsRecoveryPassword);
        Assert.False(export.HasRecoveryPassword);
        Assert.Equal(Strings.Export_Recovery_PasswordSet_Button, export.RecoveryPasswordActionText);
    }

    [Fact]
    public async Task Create_WithASavedPassword_UsesItAsync()
    {
        ExportHarness harness = await CreateAsync();
        ExportViewModel export = harness.ViewModel;

        Assert.True(export.IsRecoveryPasswordSaved);
        Assert.True(export.HasRecoveryPassword);
        Assert.False(export.NeedsRecoveryPassword);
        Assert.Equal(Strings.Export_Recovery_PasswordChange_Button, export.RecoveryPasswordActionText);
        Assert.True(export.StartCommand.CanExecute(null));
    }

    [Fact]
    public async Task Toggle_IsSavedAtOnceAsync()
    {
        _harness = await ExportHarness.CreateAsync(savedPassword: Password);

        _harness.ViewModel.RecoveryEnabled = true;
        AppSettings on = await _harness.LoadSettingsAsync();
        _harness.ViewModel.RecoveryEnabled = false;
        AppSettings off = await _harness.LoadSettingsAsync();

        Assert.True(on.ExportRecoveryEnabled);
        Assert.False(off.ExportRecoveryEnabled);
    }

    [Fact]
    public async Task Create_DoesNotSaveTheSwitchByItselfAsync()
    {
        await CreateAsync();

        Assert.False(File.Exists(Path.Combine(_harness!.Root, "settings.json")));
    }

    [Fact]
    public async Task Toggle_ChangesWhetherTheStartNeedsAPasswordAsync()
    {
        _harness = await ExportHarness.CreateAsync();
        ExportViewModel export = _harness.ViewModel;
        Assert.True(export.StartCommand.CanExecute(null));

        export.RecoveryEnabled = true;

        Assert.True(export.NeedsRecoveryPassword);
        Assert.False(export.StartCommand.CanExecute(null));

        export.RecoveryEnabled = false;

        Assert.True(export.StartCommand.CanExecute(null));
    }

    [Fact]
    public async Task Start_WithoutAPassword_DoesNothingAsync()
    {
        var runs = 0;
        ExportHarness harness = await CreateAsync(savedPassword: null, runner: (request, progress, ct) =>
        {
            runs++;
            return ExportTestData.Succeed(request, progress, ct);
        });

        await harness.ViewModel.StartCommand.ExecuteAsync(null);

        Assert.Equal(0, runs);
        Assert.True(harness.ViewModel.IsOptions);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Start_PassesTheSwitchToTheExportOptionsAsync(bool recovery)
    {
        ExportOptions? seen = null;
        ExportHarness harness = await CreateAsync(recovery, runner: (request, progress, ct) =>
        {
            seen = request.Options;
            return ExportTestData.Succeed(request, progress, ct);
        });

        await harness.RunAsync();

        Assert.NotNull(seen);
        Assert.Equal(recovery, seen.EnableRecovery);
    }

    [Fact]
    public async Task SetPassword_OpensTheDialogAndSavesThePasswordAsync()
    {
        ExportHarness harness = await CreateAsync(savedPassword: null);
        TypePassword(harness.Dialogs, Password, Password);

        await harness.ViewModel.SetRecoveryPasswordCommand.ExecuteAsync(null);

        var dialog = Assert.IsType<RecoveryPasswordDialogViewModel>(Assert.Single(harness.Dialogs.Shown));
        Assert.False(dialog.IsChange);
        Assert.Equal(Password, harness.Secrets.Password);
        Assert.True(harness.ViewModel.IsRecoveryPasswordSaved);
        Assert.False(harness.ViewModel.NeedsRecoveryPassword);
        Assert.True(harness.ViewModel.StartCommand.CanExecute(null));
    }

    [Fact]
    public async Task SetPassword_ThatDoesNotMatch_IsNotSavedAsync()
    {
        ExportHarness harness = await CreateAsync(savedPassword: null);
        harness.Dialogs.OnShow = content =>
        {
            var dialog = (RecoveryPasswordDialogViewModel)content;
            dialog.Password = Password;
            dialog.ConfirmPassword = Password + "x";
            _ = dialog.AcceptCommand.ExecuteAsync(null);
            dialog.Cancel();
        };

        await harness.ViewModel.SetRecoveryPasswordCommand.ExecuteAsync(null);

        Assert.Equal(0, harness.Secrets.SaveCount);
        Assert.True(harness.ViewModel.NeedsRecoveryPassword);
        Assert.False(harness.ViewModel.StartCommand.CanExecute(null));
    }

    [Fact]
    public async Task SetPassword_ThatIsTooShort_IsNotSavedAsync()
    {
        ExportHarness harness = await CreateAsync(savedPassword: null);
        harness.Dialogs.OnShow = content =>
        {
            var dialog = (RecoveryPasswordDialogViewModel)content;
            dialog.Password = "short";
            dialog.ConfirmPassword = "short";
            _ = dialog.AcceptCommand.ExecuteAsync(null);
            dialog.Cancel();
        };

        await harness.ViewModel.SetRecoveryPasswordCommand.ExecuteAsync(null);

        Assert.Equal(0, harness.Secrets.SaveCount);
        Assert.True(harness.ViewModel.NeedsRecoveryPassword);
    }

    [Fact]
    public async Task SetPassword_Cancelled_SavesNothingAsync()
    {
        ExportHarness harness = await CreateAsync(savedPassword: null);
        harness.Dialogs.OnShow = content => content.Cancel();

        await harness.ViewModel.SetRecoveryPasswordCommand.ExecuteAsync(null);

        Assert.Equal(0, harness.Secrets.SaveCount);
        Assert.True(harness.ViewModel.NeedsRecoveryPassword);
    }

    [Fact]
    public async Task SetPassword_WhenTheStoreFails_KeepsTheDialogOpenWithAnErrorAsync()
    {
        ExportHarness harness = await CreateAsync(savedPassword: null);
        harness.Secrets.FailsToSave = true;
        RecoveryPasswordDialogViewModel? shown = null;
        harness.Dialogs.OnShow = content =>
        {
            var dialog = (RecoveryPasswordDialogViewModel)content;
            shown = dialog;
            dialog.Password = Password;
            dialog.ConfirmPassword = Password;
            _ = dialog.AcceptCommand.ExecuteAsync(null);
            dialog.Cancel();
        };

        await harness.ViewModel.SetRecoveryPasswordCommand.ExecuteAsync(null);

        Assert.NotNull(shown);
        Assert.Equal(Strings.Recovery_Password_Error_SaveFailed_Text, shown.SaveError);
        Assert.True(harness.ViewModel.NeedsRecoveryPassword);
    }

    [Fact]
    public async Task ChangePassword_UsesTheSameDialogAndReplacesThePasswordAsync()
    {
        ExportHarness harness = await CreateAsync();
        TypePassword(harness.Dialogs, "mat-khau-moi", "mat-khau-moi");

        await harness.ViewModel.SetRecoveryPasswordCommand.ExecuteAsync(null);

        var dialog = Assert.IsType<RecoveryPasswordDialogViewModel>(Assert.Single(harness.Dialogs.Shown));
        Assert.True(dialog.IsChange);
        Assert.Equal("mat-khau-moi", harness.Secrets.Password);
        Assert.True(harness.ViewModel.HasRecoveryPassword);
    }

    [Fact]
    public async Task ThePasswordForgottenElsewhere_TurnsTheScreenBackToNeedingOneAsync()
    {
        ExportHarness harness = await CreateAsync();
        Assert.True(harness.ViewModel.StartCommand.CanExecute(null));

        harness.Secrets.Password = null;
        harness.Secrets.RaiseChanged();

        Assert.False(harness.ViewModel.IsRecoveryPasswordSaved);
        Assert.True(harness.ViewModel.NeedsRecoveryPassword);
        Assert.False(harness.ViewModel.StartCommand.CanExecute(null));
    }

    [Fact]
    public async Task Run_WithAKey_SavesItWithTheSavedPasswordAsync()
    {
        ExportHarness harness = await CreateAsync(runner: SucceedWithKeyAsync);

        await harness.RunAsync();

        Assert.True(harness.ViewModel.IsDone);
        Assert.True(harness.ViewModel.IsRecoveryKeySaved);
        Assert.False(harness.ViewModel.HasRecoveryKeyError);
        RecoveryKeyListResult list = await harness.Keys.ListAsync(TestContext.Current.CancellationToken);
        RecoveryKeyInfo info = Assert.Single(list.Keys);
        Assert.Equal(2, info.CodeCount);
        RecoveryKeyOpenResult opened = await harness.Keys.OpenAsync(info.Id, Password, TestContext.Current.CancellationToken);
        Assert.True(opened.IsSuccess);
        Assert.Equal("0912345678", opened.Key!.Entries["[SĐT_001]"].Original);
        RecoveryKeyOpenResult wrong = await harness.Keys.OpenAsync(info.Id, "mat-khau-khac", TestContext.Current.CancellationToken);
        Assert.Equal(RecoveryKeyErrorCode.WrongPassword, wrong.Error);
    }

    [Fact]
    public async Task Run_WithAKey_ShowsTheDateAndTheNumberOfCodesAsync()
    {
        ExportHarness harness = await CreateAsync(runner: SucceedWithKeyAsync);

        await harness.RunAsync();

        Assert.Contains("21/12/2026 14:32", harness.ViewModel.RecoveryKeySavedText, StringComparison.Ordinal);
        Assert.Contains("2 mã", harness.ViewModel.RecoveryKeySavedText, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Run_WithoutAKey_SavesNothingAsync()
    {
        ExportHarness harness = await CreateAsync(runner: ExportTestData.Succeed);

        await harness.RunAsync();

        Assert.True(harness.ViewModel.IsDone);
        Assert.False(harness.ViewModel.IsRecoveryKeySaved);
        Assert.False(harness.ViewModel.HasRecoveryKeyError);
        Assert.False(Directory.Exists(harness.Keys.Folder));
    }

    [Fact]
    public async Task Run_WithRecoveryOnButNoCode_SaysThereIsNoKeyToSaveAsync()
    {
        // Allow restore is on, the files were written, but no value became a code (the files hold none): no key exists.
        ExportHarness harness = await CreateAsync(runner: ExportTestData.Succeed);

        await harness.RunAsync();

        Assert.True(harness.ViewModel.IsDone);
        Assert.True(harness.ViewModel.IsRecoveryKeyMissing);
        Assert.False(harness.ViewModel.IsRecoveryKeySaved);
        Assert.False(harness.ViewModel.HasRecoveryKeyError);
        Assert.Contains("[SĐT_001]", Strings.Export_RecoveryKey_None_Text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Run_WithRecoveryOff_ShowsNoNoteAboutTheKeyAsync()
    {
        ExportHarness harness = await CreateAsync(recovery: false, runner: ExportTestData.Succeed);

        await harness.RunAsync();

        Assert.False(harness.ViewModel.IsRecoveryKeyMissing);
        Assert.False(harness.ViewModel.IsRecoveryKeySaved);
    }

    [Fact]
    public async Task Run_WithAKey_ShowsNoMissingKeyNoteAsync()
    {
        ExportHarness harness = await CreateAsync(runner: SucceedWithKeyAsync);

        await harness.RunAsync();

        Assert.True(harness.ViewModel.IsRecoveryKeySaved);
        Assert.False(harness.ViewModel.IsRecoveryKeyMissing);
    }

    [Fact]
    public async Task OpenRestore_AsksTheHostToOpenTheRestorePageAndKeepsTheResultAsync()
    {
        ExportHarness harness = await CreateAsync(runner: SucceedWithKeyAsync);
        await harness.RunAsync();
        int requested = 0;
        harness.ViewModel.RestoreRequested += (_, _) => requested++;

        harness.ViewModel.OpenRestoreCommand.Execute(null);

        Assert.Equal(1, requested);
        Assert.True(harness.ViewModel.IsDone);
        Assert.True(harness.ViewModel.IsRecoveryKeySaved);
    }

    [Fact]
    public async Task Run_WhenTheKeyCannotBeWritten_ShowsANoticeAndStillFinishesAsync()
    {
        ExportHarness harness = await CreateAsync(runner: SucceedWithKeyAsync);

        // A file where the keys folder should be: nothing can be created below it, like a locked or full disk.
        await File.WriteAllTextAsync(harness.Keys.Folder, "x", TestContext.Current.CancellationToken);

        await harness.RunAsync();

        Assert.True(harness.ViewModel.IsDone);
        Assert.False(harness.ViewModel.IsRecoveryKeySaved);
        Assert.True(harness.ViewModel.HasRecoveryKeyError);
        Assert.Equal(Strings.Export_RecoveryKey_Failed_Io_Text, harness.ViewModel.RecoveryKeyErrorText);
        Assert.Equal(2, harness.ViewModel.Rows.Count(row => row.CanOpen));
    }

    [Fact]
    public async Task Run_WhenThePasswordIsGoneAtTheEnd_ShowsANoticeAsync()
    {
        ExportHarness? self = null;
        ExportHarness harness = await CreateAsync(runner: async (request, progress, ct) =>
        {
            self!.Secrets.Password = null;
            return await SucceedWithKeyAsync(request, progress, ct);
        });
        self = harness;

        await harness.RunAsync();

        Assert.True(harness.ViewModel.IsDone);
        Assert.False(harness.ViewModel.IsRecoveryKeySaved);
        Assert.Equal(Strings.Export_RecoveryKey_Failed_NoPassword_Text, harness.ViewModel.RecoveryKeyErrorText);
        Assert.False(Directory.Exists(harness.Keys.Folder));
    }

    [Fact]
    public async Task Run_TheNoticesNeverContainThePasswordOrAValueAsync()
    {
        ExportHarness harness = await CreateAsync(runner: SucceedWithKeyAsync);
        await File.WriteAllTextAsync(harness.Keys.Folder, "x", TestContext.Current.CancellationToken);

        await harness.RunAsync();

        Assert.DoesNotContain(Password, harness.ViewModel.RecoveryKeyErrorText, StringComparison.Ordinal);
        Assert.DoesNotContain("0912345678", harness.ViewModel.RecoveryKeyErrorText, StringComparison.Ordinal);
        Assert.DoesNotContain(Password, harness.ViewModel.RecoveryKeySavedText, StringComparison.Ordinal);
    }

    [Fact]
    public async Task CopyPrompt_PutsTheInstructionOnTheClipboardAsync()
    {
        ExportHarness harness = await CreateAsync(runner: SucceedWithKeyAsync);
        await harness.RunAsync();

        await harness.ViewModel.CopyRecoveryPromptCommand.ExecuteAsync(null);

        Assert.Equal(Strings.Recovery_AiPrompt_Text, harness.Clipboard.Text);
        Assert.Equal(harness.ViewModel.RecoveryPromptText, harness.Clipboard.Text);
        Assert.Equal(Strings.Export_RecoveryKey_Copied_Text, harness.ViewModel.ActionMessage);
        Assert.False(harness.ViewModel.IsActionError);
    }

    [Fact]
    public async Task CopyPrompt_WhenTheClipboardFails_ShowsAnErrorAsync()
    {
        ExportHarness harness = await CreateAsync(runner: SucceedWithKeyAsync);
        await harness.RunAsync();
        harness.Clipboard.Fails = true;

        await harness.ViewModel.CopyRecoveryPromptCommand.ExecuteAsync(null);

        Assert.Equal(Strings.Export_RecoveryKey_CopyFailed_Text, harness.ViewModel.ActionMessage);
        Assert.True(harness.ViewModel.IsActionError);
    }

    [Fact]
    public async Task Prompt_AsksToKeepEveryCodeAsWrittenAsync()
    {
        ExportHarness harness = await CreateAsync();

        string prompt = harness.ViewModel.RecoveryPromptText;

        Assert.Contains("[SĐT_001]", prompt, StringComparison.Ordinal);
        Assert.Contains("giữ nguyên từng mã", prompt, StringComparison.Ordinal);
    }

    [Fact]
    public async Task TheTextsOfTheOptions_NameTheFolderOfTheKeysAndTheFileCountAsync()
    {
        ExportHarness harness = await CreateAsync();

        Assert.Contains(harness.Keys.Folder, harness.ViewModel.RecoveryFolderText, StringComparison.Ordinal);
        Assert.Contains("1 khóa cho cả 2 file", harness.ViewModel.RecoveryPrivacyBeforeText, StringComparison.Ordinal);
    }
}
