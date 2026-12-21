using System.Globalization;
using System.Text;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using Veil.App.Resources;
using Veil.App.ViewModels.Dialogs;
using Veil.Core.Restoration;

namespace Veil.App.ViewModels.Export;

// "Allow restore" (plan 24, ADR-019): the switch, the password of the key, saving the key after the export, and the instruction for the AI.
public sealed partial class ExportViewModel
{
    private static readonly CompositeFormat _recoveryFolderFormat = CompositeFormat.Parse(Strings.Export_Recovery_Folder_Format);
    private static readonly CompositeFormat _recoveryPrivacyFormat = CompositeFormat.Parse(Strings.Export_Recovery_Privacy_Before_Format);
    private static readonly CompositeFormat _recoveryKeySavedFormat = CompositeFormat.Parse(Strings.Export_RecoveryKey_Saved_Format);

    /// <summary>Gets or sets a value indicating whether this export can be restored later (every rule then uses pseudonyms and a key is saved). Saved as the default for the next time.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(NeedsRecoveryPassword), nameof(HasRecoveryPassword))]
    [NotifyCanExecuteChangedFor(nameof(StartCommand))]
    public partial bool RecoveryEnabled { get; set; }

    /// <summary>Gets a value indicating whether a password for the key is saved on this machine.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(NeedsRecoveryPassword), nameof(HasRecoveryPassword), nameof(RecoveryPasswordActionText))]
    [NotifyCanExecuteChangedFor(nameof(StartCommand))]
    public partial bool IsRecoveryPasswordSaved { get; private set; }

    /// <summary>Gets a value indicating whether restore is on and a saved password is in use ("Dùng mật khẩu đã lưu · Đổi").</summary>
    public bool HasRecoveryPassword => RecoveryEnabled && IsRecoveryPasswordSaved;

    /// <summary>Gets a value indicating whether restore is on but no password is set, so the export cannot start.</summary>
    public bool NeedsRecoveryPassword => RecoveryEnabled && !IsRecoveryPasswordSaved;

    /// <summary>Gets the text of the password button: "Đặt mật khẩu", or "Đổi" when a password is saved.</summary>
    public string RecoveryPasswordActionText => IsRecoveryPasswordSaved ? Strings.Export_Recovery_PasswordChange_Button : Strings.Export_Recovery_PasswordSet_Button;

    /// <summary>Gets where the key is kept: <c>Thư mục dữ liệu của Veil · C:\...\keys</c>.</summary>
    public string RecoveryFolderText => string.Format(CultureInfo.CurrentCulture, _recoveryFolderFormat, _keyStore.Folder);

    /// <summary>Gets the note about the key file, with the number of files: <c>Khóa được mã hóa bằng mật khẩu, 1 khóa cho cả 5 file. </c>.</summary>
    public string RecoveryPrivacyBeforeText => string.Format(CultureInfo.CurrentCulture, _recoveryPrivacyFormat, Rows.Count);

    /// <summary>Gets the instruction the user sends to the AI with the cleaned files.</summary>
    public string RecoveryPromptText { get; } = Strings.Recovery_AiPrompt_Text;

    /// <summary>Gets a value indicating whether the key of this export was saved (the result shows the key card).</summary>
    [ObservableProperty]
    public partial bool IsRecoveryKeySaved { get; private set; }

    /// <summary>Gets the line under the title of the key card: <c>Lô 21/12/2026 14:32 · 2.958 mã · ...</c>.</summary>
    [ObservableProperty]
    public partial string RecoveryKeySavedText { get; private set; } = string.Empty;

    /// <summary>Gets a value indicating whether allow restore was on and files were written, but no value became a code, so there is no key to save (the result says so).</summary>
    [ObservableProperty]
    public partial bool IsRecoveryKeyMissing { get; private set; }

    /// <summary>Gets the message of the failed save of the key; null when the key was saved or there was none.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasRecoveryKeyError))]
    public partial string? RecoveryKeyErrorText { get; private set; }

    /// <summary>Gets a value indicating whether <see cref="RecoveryKeyErrorText"/> has text.</summary>
    public bool HasRecoveryKeyError => RecoveryKeyErrorText is not null;

    partial void OnRecoveryEnabledChanged(bool value)
    {
        if (!_initializing)
        {
            EnqueueSave(settings => settings with { ExportRecoveryEnabled = value });
        }
    }

    // The dialog sets the password (or changes the saved one) and saves it through the secret store; the button state follows the store.
    [RelayCommand(CanExecute = nameof(IsOptions))]
    private async Task SetRecoveryPasswordAsync()
    {
        var dialog = new RecoveryPasswordDialogViewModel(IsRecoveryPasswordSaved, SavePasswordAsync);
        try
        {
            await _dialogs.ShowAsync(dialog, _lifetime.Token);
        }
        catch (OperationCanceledException)
        {
            // The screen was disposed while the dialog was open.
        }
        finally
        {
            IsRecoveryPasswordSaved = _secrets.HasPassword;
        }
    }

    private async Task<bool> SavePasswordAsync(string password)
    {
        try
        {
            return await _secrets.SavePasswordAsync(password, _lifetime.Token);
        }
        catch (OperationCanceledException)
        {
            return false;
        }
    }

    // The card of the saved key offers the Restore page; the page that shows this screen opens it.
    [RelayCommand]
    private void OpenRestore() => RestoreRequested?.Invoke(this, EventArgs.Empty);

    [RelayCommand]
    private async Task CopyRecoveryPromptAsync()
    {
        try
        {
            await _clipboard.SetTextAsync(RecoveryPromptText);
            SetActionMessage(Strings.Export_RecoveryKey_Copied_Text, isError: false);
        }
        catch (Exception exception)
        {
            LogClipboardFailed(exception);
            SetActionMessage(Strings.Export_RecoveryKey_CopyFailed_Text, isError: true);
        }
    }

    private void OnSecretsChanged(object? sender, EventArgs e)
    {
        // The store raises the event on the caller's context, which is the UI thread; without a UI context (tests) it is applied directly.
        if (_uiContext is { } context && SynchronizationContext.Current != context)
        {
            context.Post(_ => IsRecoveryPasswordSaved = _secrets.HasPassword, null);
            return;
        }

        IsRecoveryPasswordSaved = _secrets.HasPassword;
    }

    // Saves the key of the export with the saved password. It never throws: a failure becomes a notice on the result, and the files stay as they are.
    private async Task SaveRecoveryKeyAsync(RecoveryKey key)
    {
        RecoveryKeyErrorText = null;
        IsRecoveryKeySaved = false;

        string? password = null;
        try
        {
            password = await _secrets.TryGetPasswordAsync(CancellationToken.None);
        }
        catch (Exception exception)
        {
            LogSecretReadFailed(exception);
        }

        if (password is null)
        {
            LogRecoveryKeyNotSaved(RecoveryKeyErrorCode.InvalidPassword);
            RecoveryKeyErrorText = Strings.Export_RecoveryKey_Failed_NoPassword_Text;
            return;
        }

        RecoveryKeyOperationResult saved;
        try
        {
            // The store derives the encryption key off the calling thread; not cancelled by the screen, so the key is kept even if the user leaves.
            saved = await _keyStore.SaveAsync(key, password, CancellationToken.None);
        }
        catch (Exception exception)
        {
            LogRecoveryKeyCrashed(exception);
            RecoveryKeyErrorText = Strings.Export_RecoveryKey_Failed_Other_Text;
            return;
        }

        if (saved.Error is { } error)
        {
            LogRecoveryKeyNotSaved(error);
            RecoveryKeyErrorText = RecoveryKeyErrorTexts.For(error);
            return;
        }

        DateTimeOffset local = TimeZoneInfo.ConvertTime(key.CreatedAt, _timeProvider.LocalTimeZone);
        RecoveryKeySavedText = string.Format(
            CultureInfo.CurrentCulture,
            _recoveryKeySavedFormat,
            local.ToString("dd/MM/yyyy HH:mm", CultureInfo.CurrentCulture),
            FileSizeFormatter.FormatCount(key.Entries.Count));
        IsRecoveryKeySaved = true;
        LogRecoveryKeySaved(key.Id, key.Entries.Count);
    }

    // Log messages carry key ids, counts and error codes only, never values or the password.
    [LoggerMessage(Level = LogLevel.Information, Message = "Saved the recovery key {KeyId} with {CodeCount} codes after the export")]
    private partial void LogRecoveryKeySaved(Guid keyId, int codeCount);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The recovery key of the export was not saved ({Error})")]
    private partial void LogRecoveryKeyNotSaved(RecoveryKeyErrorCode error);

    [LoggerMessage(Level = LogLevel.Error, Message = "Saving the recovery key of the export failed unexpectedly")]
    private partial void LogRecoveryKeyCrashed(Exception exception);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Reading the saved recovery password failed")]
    private partial void LogSecretReadFailed(Exception exception);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Copying the instruction for the AI failed")]
    private partial void LogClipboardFailed(Exception exception);
}
