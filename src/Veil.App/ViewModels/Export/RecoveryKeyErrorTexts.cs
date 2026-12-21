using Veil.App.Resources;
using Veil.Core.Restoration;

namespace Veil.App.ViewModels.Export;

/// <summary>Turns the error of saving a recovery key into the message the user sees.</summary>
internal static class RecoveryKeyErrorTexts
{
    /// <summary>Gets the message for a failed save of the key of an export.</summary>
    /// <param name="code">The error.</param>
    /// <returns>A Vietnamese sentence that also tells that the exported files are fine but cannot be restored.</returns>
    internal static string For(RecoveryKeyErrorCode code) => code switch
    {
        RecoveryKeyErrorCode.IoError => Strings.Export_RecoveryKey_Failed_Io_Text,
        RecoveryKeyErrorCode.InvalidPassword => Strings.Export_RecoveryKey_Failed_NoPassword_Text,
        _ => Strings.Export_RecoveryKey_Failed_Other_Text,
    };
}
