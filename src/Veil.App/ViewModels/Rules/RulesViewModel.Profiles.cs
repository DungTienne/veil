using System.Globalization;
using CommunityToolkit.Mvvm.Input;
using Veil.App.Resources;
using Veil.App.ViewModels.Dialogs;
using Veil.Core.Profiles;

namespace Veil.App.ViewModels.Rules;

// The commands of the menu of the profile: create, rename, duplicate, delete, import, export, restore the default.
public sealed partial class RulesViewModel
{
    [RelayCommand]
    private async Task CreateProfileAsync()
    {
        var dialog = new PromptDialogViewModel(
            Strings.Rules_CreateProfile_Title,
            Strings.Rules_ProfileName_Label,
            string.Empty,
            Strings.Rules_CreateProfile_Primary_Button,
            Strings.Rules_Dialog_Cancel_Button,
            name => ValidateByRunningAsync("Create", () => _profiles.CreateAsync(name)));
        await _dialogs.ShowAsync(dialog);
    }

    [RelayCommand]
    private async Task RenameProfileAsync()
    {
        var dialog = new PromptDialogViewModel(
            Strings.Rules_RenameProfile_Title,
            Strings.Rules_ProfileName_Label,
            _profiles.Current.Name,
            Strings.Rules_RenameProfile_Primary_Button,
            Strings.Rules_Dialog_Cancel_Button,
            name => ValidateByRunningAsync("Rename", () => _profiles.RenameAsync(name)));
        await _dialogs.ShowAsync(dialog);
    }

    [RelayCommand]
    private async Task DuplicateProfileAsync() => await RunProfileOperationAsync("Duplicate", () => _profiles.DuplicateAsync());

    [RelayCommand]
    private async Task DeleteProfileAsync()
    {
        bool confirmed = await _dialogs.ConfirmAsync(
            Strings.Rules_DeleteProfile_Title,
            string.Format(CultureInfo.CurrentCulture, _deleteProfileFormat, _profiles.Current.Name),
            Strings.Rules_DeleteProfile_Primary_Button,
            Strings.Rules_Dialog_Cancel_Button);
        if (confirmed)
        {
            await RunProfileOperationAsync("Delete", () => _profiles.DeleteAsync());
        }
    }

    [RelayCommand]
    private async Task ImportProfileAsync()
    {
        string? path = await PickProfileFileAsync(() => _filePicker.PickOpenProfileFileAsync());
        if (path is null)
        {
            return;
        }

        ProfileOperationResult? result = await RunProfileOperationAsync("Import", () => _profiles.ImportAsync(path));
        if (result is { IsSuccess: true, Name: { } savedName })
        {
            ShowNotice(
                RulesNoticeKind.Info,
                result.AddedBuiltInKinds > 0
                    ? string.Format(CultureInfo.CurrentCulture, _importedUpgradedFormat, savedName, result.AddedBuiltInKinds)
                    : string.Format(CultureInfo.CurrentCulture, _importedFormat, savedName));
        }
    }

    [RelayCommand]
    private async Task ExportProfileAsync()
    {
        string? path = await PickProfileFileAsync(() => _filePicker.PickSaveProfileFileAsync(_profiles.Current.Name + ".json"));
        if (path is null)
        {
            return;
        }

        ProfileOperationResult? result = await RunProfileOperationAsync("Export", () => _profiles.ExportAsync(path));
        if (result is { IsSuccess: true })
        {
            ShowNotice(RulesNoticeKind.Info, string.Format(CultureInfo.CurrentCulture, _exportedFormat, Path.GetFileName(path)));
        }
    }

    [RelayCommand(CanExecute = nameof(IsDefaultProfile))]
    private async Task RestoreDefaultAsync()
    {
        bool confirmed = await _dialogs.ConfirmAsync(
            Strings.Rules_RestoreDefault_Title,
            Strings.Rules_RestoreDefault_Message_Text,
            Strings.Rules_RestoreDefault_Primary_Button,
            Strings.Rules_Dialog_Cancel_Button);
        if (confirmed)
        {
            await RunProfileOperationAsync("RestoreDefault", () => _profiles.RestoreDefaultAsync());
        }
    }

    // Runs an operation of the profile; a failure shows in the notice bar. Returns null when the operation crashed.
    private async Task<ProfileOperationResult?> RunProfileOperationAsync(string operation, Func<Task<ProfileOperationResult>> run)
    {
        try
        {
            ProfileOperationResult result = await run();
            if (!result.IsSuccess)
            {
                LogProfileOperationFailed(operation, result.Error);
                ShowNotice(RulesNoticeKind.Error, ProfileErrorText.For(result.Error!.Value));
            }

            return result;
        }
        catch (Exception exception)
        {
            LogProfileOperationCrashed(operation, exception);
            ShowNotice(RulesNoticeKind.Error, ProfileErrorText.For(ProfileErrorCode.WriteFailed));
            return null;
        }
    }

    // The validator of a name dialog: it does the operation itself, so a taken or invalid name shows in the dialog.
    private async Task<string?> ValidateByRunningAsync(string operation, Func<Task<ProfileOperationResult>> run)
    {
        try
        {
            ProfileOperationResult result = await run();
            if (result.IsSuccess)
            {
                return null;
            }

            LogProfileOperationFailed(operation, result.Error);
            return ProfileErrorText.For(result.Error!.Value);
        }
        catch (Exception exception)
        {
            LogProfileOperationCrashed(operation, exception);
            return ProfileErrorText.For(ProfileErrorCode.WriteFailed);
        }
    }

    private async Task<string?> PickProfileFileAsync(Func<Task<string?>> pick)
    {
        try
        {
            return await pick();
        }
        catch (Exception exception)
        {
            LogPickerFailed(exception);
            ShowNotice(RulesNoticeKind.Error, Strings.Rules_Notice_PickerFailed_Text);
            return null;
        }
    }
}
