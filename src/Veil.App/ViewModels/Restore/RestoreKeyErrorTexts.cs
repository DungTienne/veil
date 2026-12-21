using Veil.App.Resources;
using Veil.Core.Restoration;

namespace Veil.App.ViewModels.Restore;

/// <summary>Turns the error of an operation on a recovery key into the message the restore page shows.</summary>
internal static class RestoreKeyErrorTexts
{
    /// <summary>Gets the message for an error of the key store.</summary>
    /// <param name="code">The error.</param>
    /// <returns>A Vietnamese sentence.</returns>
    internal static string For(RecoveryKeyErrorCode code) => code switch
    {
        RecoveryKeyErrorCode.WrongPassword => Strings.Restore_Key_Error_WrongPassword_Text,
        RecoveryKeyErrorCode.InvalidPassword => Strings.Restore_Key_Error_InvalidPassword_Text,
        RecoveryKeyErrorCode.Corrupted => Strings.Restore_Key_Error_Corrupted_Text,
        RecoveryKeyErrorCode.NewerVersion => Strings.Restore_Key_Error_NewerVersion_Text,
        RecoveryKeyErrorCode.NotFound => Strings.Restore_Key_Error_NotFound_Text,
        RecoveryKeyErrorCode.AlreadyExists => Strings.Restore_Key_Error_AlreadyExists_Text,
        RecoveryKeyErrorCode.DestinationExists => Strings.Restore_Key_Error_DestinationExists_Text,
        _ => Strings.Restore_Key_Error_Io_Text,
    };
}
