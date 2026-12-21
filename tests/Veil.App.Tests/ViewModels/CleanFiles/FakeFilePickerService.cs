using Veil.App.Services;

namespace Veil.App.Tests.ViewModels.CleanFiles;

/// <summary>Hand-written picker fake: returns what the test sets.</summary>
internal sealed class FakeFilePickerService : IFilePickerService
{
    /// <summary>Gets or sets the files the next file picker returns.</summary>
    public IReadOnlyList<string> Files { get; set; } = [];

    /// <summary>Gets or sets the folder the next folder picker returns.</summary>
    public string? Folder { get; set; }

    /// <summary>Gets or sets the path the next save picker returns; null is a cancel.</summary>
    public string? SavePath { get; set; }

    /// <summary>Gets or sets the path the next profile open picker returns; null is a cancel.</summary>
    public string? ProfileOpenPath { get; set; }

    /// <summary>Gets or sets the path the next profile save picker returns; null is a cancel.</summary>
    public string? ProfileSavePath { get; set; }

    /// <summary>Gets or sets the path the next recovery key open picker returns; null is a cancel.</summary>
    public string? RecoveryKeyOpenPath { get; set; }

    /// <summary>Gets or sets the path the next recovery key save picker returns; null is a cancel.</summary>
    public string? RecoveryKeySavePath { get; set; }

    /// <summary>Gets or sets an error the pickers throw instead of returning, or null.</summary>
    public Exception? Failure { get; set; }

    /// <summary>Gets the titles of the folder pickers that were opened with a title.</summary>
    public List<string> FolderTitles { get; } = [];

    /// <summary>Gets what the save picker was asked for: the suggested name and the folder it starts in.</summary>
    public List<(string SuggestedName, string? InitialFolder)> SavePrompts { get; } = [];

    /// <inheritdoc />
    public Task<IReadOnlyList<string>> PickFilesAsync(CancellationToken ct = default) =>
        Failure is null ? Task.FromResult(Files) : Task.FromException<IReadOnlyList<string>>(Failure);

    /// <inheritdoc />
    public Task<string?> PickFolderAsync(CancellationToken ct = default) =>
        Failure is null ? Task.FromResult(Folder) : Task.FromException<string?>(Failure);

    /// <inheritdoc />
    public Task<string?> PickFolderAsync(string title, CancellationToken ct = default)
    {
        FolderTitles.Add(title);
        return PickFolderAsync(ct);
    }

    /// <inheritdoc />
    public Task<string?> PickSaveFileAsync(string suggestedName, string? initialFolder, CancellationToken ct = default)
    {
        SavePrompts.Add((suggestedName, initialFolder));
        return Failure is null ? Task.FromResult(SavePath) : Task.FromException<string?>(Failure);
    }

    /// <inheritdoc />
    public Task<string?> PickOpenProfileFileAsync(CancellationToken ct = default) =>
        Failure is null ? Task.FromResult(ProfileOpenPath) : Task.FromException<string?>(Failure);

    /// <inheritdoc />
    public Task<string?> PickSaveProfileFileAsync(string suggestedName, CancellationToken ct = default)
    {
        SavePrompts.Add((suggestedName, null));
        return Failure is null ? Task.FromResult(ProfileSavePath) : Task.FromException<string?>(Failure);
    }

    /// <inheritdoc />
    public Task<string?> PickOpenRecoveryKeyFileAsync(CancellationToken ct = default) =>
        Failure is null ? Task.FromResult(RecoveryKeyOpenPath) : Task.FromException<string?>(Failure);

    /// <inheritdoc />
    public Task<string?> PickSaveRecoveryKeyFileAsync(string suggestedName, CancellationToken ct = default)
    {
        SavePrompts.Add((suggestedName, null));
        return Failure is null ? Task.FromResult(RecoveryKeySavePath) : Task.FromException<string?>(Failure);
    }
}
