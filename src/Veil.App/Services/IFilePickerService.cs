namespace Veil.App.Services;

/// <summary>Lets the user pick files or a folder with the system pickers.</summary>
public interface IFilePickerService
{
    /// <summary>Opens the file picker, filtered to the supported Word and Excel files (.docx, .xlsx, .xls), with multi-select.</summary>
    /// <param name="ct">Cancels the wait before the picker opens. An open picker cannot be closed from code.</param>
    /// <returns>The full local paths of the picked files; empty when the user cancels or the picker is not available.</returns>
    Task<IReadOnlyList<string>> PickFilesAsync(CancellationToken ct = default);

    /// <summary>Opens the folder picker.</summary>
    /// <param name="ct">Cancels the wait before the picker opens. An open picker cannot be closed from code.</param>
    /// <returns>The full local path of the picked folder; null when the user cancels or the picker is not available.</returns>
    Task<string?> PickFolderAsync(CancellationToken ct = default);

    /// <summary>Opens the folder picker with a title of the caller.</summary>
    /// <param name="title">The title of the picker.</param>
    /// <param name="ct">Cancels the wait before the picker opens. An open picker cannot be closed from code.</param>
    /// <returns>The full local path of the picked folder; null when the user cancels or the picker is not available.</returns>
    Task<string?> PickFolderAsync(string title, CancellationToken ct = default);

    /// <summary>Opens the "save as" picker for the report (an .xlsx file).</summary>
    /// <param name="suggestedName">The file name offered to the user.</param>
    /// <param name="initialFolder">The folder the picker starts in; null or a folder that does not exist leaves it to the system.</param>
    /// <param name="ct">Cancels the wait before the picker opens. An open picker cannot be closed from code.</param>
    /// <returns>The full local path the user chose (with the .xlsx extension); null when the user cancels or the picker is not available.</returns>
    Task<string?> PickSaveFileAsync(string suggestedName, string? initialFolder, CancellationToken ct = default);

    /// <summary>Opens the file picker for one profile file (.json) to import.</summary>
    /// <param name="ct">Cancels the wait before the picker opens. An open picker cannot be closed from code.</param>
    /// <returns>The full local path of the picked file; null when the user cancels or the picker is not available.</returns>
    Task<string?> PickOpenProfileFileAsync(CancellationToken ct = default);

    /// <summary>Opens the "save as" picker for a profile file (.json).</summary>
    /// <param name="suggestedName">The file name offered to the user, with or without the extension.</param>
    /// <param name="ct">Cancels the wait before the picker opens. An open picker cannot be closed from code.</param>
    /// <returns>The full local path the user chose (with the .json extension); null when the user cancels or the picker is not available.</returns>
    Task<string?> PickSaveProfileFileAsync(string suggestedName, CancellationToken ct = default);

    /// <summary>Opens the file picker for one recovery key file (.veilkey) to import.</summary>
    /// <param name="ct">Cancels the wait before the picker opens. An open picker cannot be closed from code.</param>
    /// <returns>The full local path of the picked file; null when the user cancels or the picker is not available.</returns>
    Task<string?> PickOpenRecoveryKeyFileAsync(CancellationToken ct = default);

    /// <summary>Opens the "save as" picker for a recovery key file (.veilkey).</summary>
    /// <param name="suggestedName">The file name offered to the user, with or without the extension.</param>
    /// <param name="ct">Cancels the wait before the picker opens. An open picker cannot be closed from code.</param>
    /// <returns>The full local path the user chose (with the .veilkey extension); null when the user cancels or the picker is not available.</returns>
    Task<string?> PickSaveRecoveryKeyFileAsync(string suggestedName, CancellationToken ct = default);
}
