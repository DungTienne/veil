using System.Collections.ObjectModel;
using System.Globalization;
using System.Text;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using Veil.App.Resources;
using Veil.Core.Restoration;

namespace Veil.App.ViewModels.Restore;

// The panel of recovery keys: list, open with the saved password, ask for a password, import, export and delete.
public sealed partial class RestoreViewModel
{
    // Parsed once: the strings come from resources, which do not change while the app runs.
    private static readonly CompositeFormat _promptTitleFormat = CompositeFormat.Parse(Strings.Restore_Key_Prompt_Title_Format);
    private static readonly CompositeFormat _brokenFormat = CompositeFormat.Parse(Strings.Restore_Key_Broken_Format);
    private static readonly CompositeFormat _deleteTitleFormat = CompositeFormat.Parse(Strings.Restore_Key_Delete_Title_Format);
    private static readonly CompositeFormat _deleteMessageFormat = CompositeFormat.Parse(Strings.Restore_Key_Delete_Message_Format);
    private static readonly CompositeFormat _exportedFormat = CompositeFormat.Parse(Strings.Restore_Key_Exported_Format);

    private bool _isUnlocking;

    // True once the user chose a key; until then the suggestion (the key that fits the files best) is chosen for them.
    private bool _userPickedKey;

    /// <summary>Gets a value indicating whether the list of keys was read (an empty list before that is not "no key").</summary>
    [ObservableProperty]
    public partial bool KeysLoaded { get; private set; }

    /// <summary>Gets the key files that could not be read, as one line each: the file name and the reason.</summary>
    public ObservableCollection<string> BrokenKeys { get; } = [];

    /// <summary>Gets a value indicating whether any key file could not be read.</summary>
    public bool HasBrokenKeys => BrokenKeys.Count > 0;

    /// <summary>Gets the key in use; null when there is none.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(RestoreCommand))]
    public partial RestoreKeyViewModel? SelectedKey { get; private set; }

    /// <summary>Gets the locked key whose password the user is asked for; null when no password is asked.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsPrompting), nameof(PromptTitle))]
    [NotifyCanExecuteChangedFor(nameof(UnlockCommand))]
    public partial RestoreKeyViewModel? PromptKey { get; private set; }

    /// <summary>Gets or sets the password typed for <see cref="PromptKey"/>. Never logged.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(UnlockCommand))]
    public partial string PromptPassword { get; set; } = string.Empty;

    /// <summary>Gets or sets a value indicating whether the password is saved for the Windows account once it opens the key.</summary>
    [ObservableProperty]
    public partial bool RememberPassword { get; set; } = true;

    /// <summary>Gets or sets a value indicating whether the typed password is shown.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(RevealLabel))]
    public partial bool IsPasswordRevealed { get; set; }

    /// <summary>Gets the message under the password field (wrong password and so on); null when there is none.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasPromptError))]
    public partial string? PromptError { get; private set; }

    /// <summary>Gets a value indicating whether <see cref="PromptError"/> has text.</summary>
    public bool HasPromptError => PromptError is not null;

    /// <summary>Gets a value indicating whether a password is saved for the Windows account of this machine.</summary>
    [ObservableProperty]
    public partial bool HasSavedPassword { get; private set; }

    /// <summary>Gets the message of the last action on the keys; null when there is none.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasKeyNotice))]
    public partial string? KeyNotice { get; private set; }

    /// <summary>Gets a value indicating whether <see cref="KeyNotice"/> is an error.</summary>
    [ObservableProperty]
    public partial bool IsKeyNoticeError { get; private set; }

    /// <summary>Gets a value indicating whether <see cref="KeyNotice"/> has text.</summary>
    public bool HasKeyNotice => KeyNotice is not null;

    /// <summary>Gets a value indicating whether the password prompt is shown.</summary>
    public bool IsPrompting => PromptKey is not null;

    /// <summary>Gets the label of the password field: <c>Mật khẩu của khóa "Lô 02/12/2026 16:20"</c>.</summary>
    public string PromptTitle => PromptKey is { } key ? string.Format(CultureInfo.CurrentCulture, _promptTitleFormat, key.Title) : string.Empty;

    /// <summary>Gets the accessible name and tooltip of the eye button of the password field.</summary>
    public string RevealLabel => IsPasswordRevealed ? Strings.Restore_Key_Password_Hide_Label : Strings.Restore_Key_Password_Show_Label;

    /// <summary>Gets a value indicating whether at least one key is listed.</summary>
    public bool HasKeys => Keys.Count > 0;

    /// <summary>Gets the number shown next to the title of the panel.</summary>
    public string KeyCountText => FileSizeFormatter.FormatCount(Keys.Count);

    partial void OnKeysLoadedChanged(bool value) => RaiseLayoutChanged();

    partial void OnSelectedKeyChanged(RestoreKeyViewModel? oldValue, RestoreKeyViewModel? newValue)
    {
        if (oldValue is not null)
        {
            oldValue.IsSelected = false;
        }

        if (newValue is not null)
        {
            newValue.IsSelected = true;
        }

        RebuildTextRestorer();
        UpdateFileMatches();
    }

    private void OnSecretsChanged(object? sender, EventArgs e)
    {
        // The store raises the event on the context of the caller, which is the UI thread; without a UI context (tests) it is applied directly.
        if (_uiContext is { } context && SynchronizationContext.Current != context)
        {
            context.Post(_ => HasSavedPassword = _secrets.HasPassword, null);
            return;
        }

        HasSavedPassword = _secrets.HasPassword;
    }

    private void SetKeyNotice(string text, bool isError)
    {
        KeyNotice = text;
        IsKeyNoticeError = isError;
    }

    [RelayCommand]
    private void DismissKeyNotice() => KeyNotice = null;

    // Reads the list of keys and opens what the saved password opens. The key to select afterwards may be given (an imported key).
    private async Task LoadKeysAsync(Guid? select = null)
    {
        RecoveryKeyListResult list;
        try
        {
            list = await _keyStore.ListAsync(_lifetime.Token);
        }
        catch (OperationCanceledException)
        {
            return;
        }
        catch (Exception exception)
        {
            LogKeyListFailed(exception);
            SetKeyNotice(Strings.Restore_Key_ListFailed_Text, isError: true);
            KeysLoaded = true;
            return;
        }

        Dictionary<Guid, RestoreKeyViewModel> known = Keys.ToDictionary(static key => key.Id);
        Keys.Clear();
        foreach (RecoveryKeyInfo info in list.Keys)
        {
            Keys.Add(known.TryGetValue(info.Id, out RestoreKeyViewModel? existing) ? existing : new RestoreKeyViewModel(info, _timeProvider.LocalTimeZone));
        }

        BrokenKeys.Clear();
        foreach (BrokenRecoveryKeyFile broken in list.Broken)
        {
            BrokenKeys.Add(string.Format(CultureInfo.CurrentCulture, _brokenFormat, broken.FileName, RestoreKeyErrorTexts.For(broken.Error)));
        }

        OnPropertyChanged(nameof(HasBrokenKeys));
        if (SelectedKey is not null && !Keys.Contains(SelectedKey))
        {
            SelectedKey = null;
            PromptKey = null;
        }

        KeysLoaded = true;
        LogKeysListed(Keys.Count, BrokenKeys.Count);

        await OpenKeysAsync();

        if (select is { } id && Keys.FirstOrDefault(key => key.Id == id) is { } chosen)
        {
            ChooseKey(chosen, userPicked: true);
        }
        else if (SelectedKey is null && (Keys.FirstOrDefault(static key => key.IsOpen) ?? Keys.FirstOrDefault(static key => key.IsLocked)) is { } first)
        {
            ChooseKey(first, userPicked: false);
        }

        RecomputeSuggestions();
        RebuildTextRestorer();
    }

    // Opens every key that is not open yet with the saved password; a key that the password does not open stays locked.
    private async Task OpenKeysAsync()
    {
        string? password = await ReadSavedPasswordAsync();
        foreach (RestoreKeyViewModel key in Keys.Where(static key => key.IsLocked || key.IsOpening).ToList())
        {
            if (password is null)
            {
                key.SetLocked();
                continue;
            }

            key.SetOpening();
            try
            {
                await OpenKeyAsync(key, password);
            }
            catch (OperationCanceledException)
            {
                key.SetLocked();
                return;
            }
        }

        RestoreCommand.NotifyCanExecuteChanged();
    }

    private async Task<string?> ReadSavedPasswordAsync()
    {
        try
        {
            return await _secrets.TryGetPasswordAsync(_lifetime.Token);
        }
        catch (OperationCanceledException)
        {
            return null;
        }
        catch (Exception exception)
        {
            LogSecretReadFailed(exception);
            return null;
        }
    }

    // Opens one key and sets its state. Returns the error, or null when the key is open.
    private async Task<RecoveryKeyErrorCode?> OpenKeyAsync(RestoreKeyViewModel key, string password)
    {
        RecoveryKeyOpenResult result;
        try
        {
            result = await _keyStore.OpenAsync(key.Id, password, _lifetime.Token);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception exception)
        {
            LogKeyOpenCrashed(exception);
            key.SetUnreadable(RestoreKeyErrorTexts.For(RecoveryKeyErrorCode.IoError));
            return RecoveryKeyErrorCode.IoError;
        }

        if (result.Key is { } opened)
        {
            key.SetOpened(opened);
            LogKeyOpened(key.Id, opened.Entries.Count);
            return null;
        }

        RecoveryKeyErrorCode error = result.Error ?? RecoveryKeyErrorCode.Corrupted;
        if (error is RecoveryKeyErrorCode.WrongPassword or RecoveryKeyErrorCode.InvalidPassword)
        {
            key.SetLocked();
        }
        else
        {
            key.SetUnreadable(RestoreKeyErrorTexts.For(error));
        }

        return error;
    }

    private void ChooseKey(RestoreKeyViewModel key, bool userPicked)
    {
        if (userPicked)
        {
            _userPickedKey = true;
        }

        SelectedKey = key;
        PromptKey = key.IsLocked ? key : null;
        PromptPassword = string.Empty;
        PromptError = null;
        IsPasswordRevealed = false;
        RestoreCommand.NotifyCanExecuteChanged();
    }

    [RelayCommand(CanExecute = nameof(CanChangeKey))]
    private void SelectKey(RestoreKeyViewModel? key)
    {
        if (key is null || key.IsUnreadable || key.IsOpening)
        {
            return;
        }

        ChooseKey(key, userPicked: true);
    }

    private bool CanUnlock() => PromptKey is not null && PromptPassword.Length > 0 && !_isUnlocking;

    [RelayCommand(CanExecute = nameof(CanUnlock))]
    private async Task UnlockAsync()
    {
        if (PromptKey is not { } key)
        {
            return;
        }

        string password = PromptPassword;
        _isUnlocking = true;
        UnlockCommand.NotifyCanExecuteChanged();
        PromptError = null;
        try
        {
            RecoveryKeyErrorCode? error = await OpenKeyAsync(key, password);
            if (error is not null)
            {
                PromptError = RestoreKeyErrorTexts.For(error.Value);
                if (key.IsUnreadable)
                {
                    PromptKey = null;
                }

                return;
            }

            if (RememberPassword)
            {
                await SavePasswordAsync(password);
            }

            ChooseKey(key, userPicked: true);
            await OpenOtherLockedKeysAsync(password, key);
            RecomputeSuggestions();
            RebuildTextRestorer();
        }
        catch (OperationCanceledException)
        {
            // The page was disposed while the key was being opened.
        }
        finally
        {
            _isUnlocking = false;
            UnlockCommand.NotifyCanExecuteChanged();
            RestoreCommand.NotifyCanExecuteChanged();
        }
    }

    // Keys of one machine usually share a password: try the one that just worked on the other locked keys, quietly.
    private async Task OpenOtherLockedKeysAsync(string password, RestoreKeyViewModel except)
    {
        foreach (RestoreKeyViewModel other in Keys.Where(key => key.IsLocked && key != except).ToList())
        {
            await OpenKeyAsync(other, password);
        }
    }

    private async Task SavePasswordAsync(string password)
    {
        try
        {
            if (!await _secrets.SavePasswordAsync(password, _lifetime.Token))
            {
                SetKeyNotice(Strings.Restore_Key_Password_SaveFailed_Text, isError: true);
            }
        }
        catch (OperationCanceledException)
        {
            // The page was disposed; the key is open, the password is simply not saved.
        }
        catch (Exception exception)
        {
            LogSecretSaveFailed(exception);
            SetKeyNotice(Strings.Restore_Key_Password_SaveFailed_Text, isError: true);
        }
    }

    [RelayCommand]
    private void CancelUnlock()
    {
        PromptKey = null;
        PromptPassword = string.Empty;
        PromptError = null;
        IsPasswordRevealed = false;

        // A locked key cannot restore anything: go back to a key that is open, when there is one.
        if (SelectedKey is { IsLocked: true } && Keys.FirstOrDefault(static key => key.IsOpen) is { } open)
        {
            SelectedKey = open;
        }

        RestoreCommand.NotifyCanExecuteChanged();
    }

    [RelayCommand]
    private void ToggleReveal() => IsPasswordRevealed = !IsPasswordRevealed;

    [RelayCommand(CanExecute = nameof(CanChangeKey))]
    private async Task ImportKeyAsync()
    {
        string? path;
        try
        {
            path = await _filePicker.PickOpenRecoveryKeyFileAsync(_lifetime.Token);
        }
        catch (OperationCanceledException)
        {
            return;
        }
        catch (Exception exception)
        {
            LogPickerFailed(exception);
            return;
        }

        if (path is null)
        {
            return;
        }

        RecoveryKeyOperationResult result;
        try
        {
            result = await _keyStore.ImportAsync(path, _lifetime.Token);
        }
        catch (OperationCanceledException)
        {
            return;
        }
        catch (Exception exception)
        {
            LogKeyOperationCrashed("import", exception);
            SetKeyNotice(RestoreKeyErrorTexts.For(RecoveryKeyErrorCode.IoError), isError: true);
            return;
        }

        if (result.Error is { } error)
        {
            SetKeyNotice(RestoreKeyErrorTexts.For(error), isError: true);
            return;
        }

        SetKeyNotice(Strings.Restore_Key_Imported_Text, isError: false);
        await LoadKeysAsync(result.Id);
    }

    [RelayCommand]
    private async Task ExportKeyAsync(RestoreKeyViewModel? key)
    {
        if (key is null)
        {
            return;
        }

        string suggested = "Veil-" + TimeZoneInfo.ConvertTime(key.CreatedAt, _timeProvider.LocalTimeZone).ToString("yyyyMMdd-HHmm", CultureInfo.InvariantCulture) + ".veilkey";
        string? path;
        try
        {
            path = await _filePicker.PickSaveRecoveryKeyFileAsync(suggested, _lifetime.Token);
        }
        catch (OperationCanceledException)
        {
            return;
        }
        catch (Exception exception)
        {
            LogPickerFailed(exception);
            return;
        }

        if (path is null)
        {
            return;
        }

        RecoveryKeyOperationResult result;
        try
        {
            result = await _keyStore.ExportAsync(key.Id, path, _lifetime.Token);
        }
        catch (OperationCanceledException)
        {
            return;
        }
        catch (Exception exception)
        {
            LogKeyOperationCrashed("export", exception);
            SetKeyNotice(RestoreKeyErrorTexts.For(RecoveryKeyErrorCode.IoError), isError: true);
            return;
        }

        if (result.Error is { } error)
        {
            SetKeyNotice(RestoreKeyErrorTexts.For(error), isError: true);
            return;
        }

        SetKeyNotice(string.Format(CultureInfo.CurrentCulture, _exportedFormat, Path.GetFileName(path)), isError: false);
    }

    [RelayCommand(CanExecute = nameof(CanChangeKey))]
    private async Task DeleteKeyAsync(RestoreKeyViewModel? key)
    {
        if (key is null)
        {
            return;
        }

        string message = key.Key is { } opened
            ? string.Format(CultureInfo.CurrentCulture, _deleteMessageFormat, FileSizeFormatter.FormatCount(opened.SourceFileNames.Count))
            : Strings.Restore_Key_Delete_MessageUnknown_Text;
        bool confirmed;
        try
        {
            confirmed = await _dialogs.ConfirmAsync(
                string.Format(CultureInfo.CurrentCulture, _deleteTitleFormat, key.Title),
                message,
                Strings.Restore_Key_Delete_Primary_Button,
                Strings.Restore_Key_Delete_Cancel_Button,
                _lifetime.Token);
        }
        catch (OperationCanceledException)
        {
            return;
        }

        if (!confirmed)
        {
            return;
        }

        RecoveryKeyOperationResult result;
        try
        {
            result = await _keyStore.DeleteAsync(key.Id, _lifetime.Token);
        }
        catch (OperationCanceledException)
        {
            return;
        }
        catch (Exception exception)
        {
            LogKeyOperationCrashed("delete", exception);
            SetKeyNotice(RestoreKeyErrorTexts.For(RecoveryKeyErrorCode.IoError), isError: true);
            return;
        }

        if (result.Error is { } error && error != RecoveryKeyErrorCode.NotFound)
        {
            SetKeyNotice(RestoreKeyErrorTexts.For(error), isError: true);
            return;
        }

        SetKeyNotice(Strings.Restore_Key_Deleted_Text, isError: false);
        if (SelectedKey == key)
        {
            _userPickedKey = false;
        }

        await LoadKeysAsync();
    }

    // Log messages carry ids, counts and codes only; never a password, a value or the name of a source file.
    [LoggerMessage(Level = LogLevel.Information, Message = "Listed the recovery keys: {Count} keys, {Broken} unreadable files")]
    private partial void LogKeysListed(int count, int broken);

    [LoggerMessage(Level = LogLevel.Information, Message = "Opened the recovery key {KeyId} with {CodeCount} codes")]
    private partial void LogKeyOpened(Guid keyId, int codeCount);

    [LoggerMessage(Level = LogLevel.Error, Message = "Listing the recovery keys failed")]
    private partial void LogKeyListFailed(Exception exception);

    [LoggerMessage(Level = LogLevel.Error, Message = "Opening a recovery key failed unexpectedly")]
    private partial void LogKeyOpenCrashed(Exception exception);

    [LoggerMessage(Level = LogLevel.Error, Message = "The {Operation} of a recovery key failed unexpectedly")]
    private partial void LogKeyOperationCrashed(string operation, Exception exception);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Reading the saved recovery password failed")]
    private partial void LogSecretReadFailed(Exception exception);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Saving the recovery password failed")]
    private partial void LogSecretSaveFailed(Exception exception);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The file picker failed")]
    private partial void LogPickerFailed(Exception exception);
}
