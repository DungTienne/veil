using Veil.App.Services;

namespace Veil.App.Tests.ViewModels.CleanFiles;

/// <summary>Hand-written picker fake: returns what the test sets.</summary>
internal sealed class FakeFilePickerService : IFilePickerService
{
    /// <summary>Gets or sets the files the next file picker returns.</summary>
    public IReadOnlyList<string> Files { get; set; } = [];

    /// <summary>Gets or sets the folder the next folder picker returns.</summary>
    public string? Folder { get; set; }

    /// <summary>Gets or sets an error the pickers throw instead of returning, or null.</summary>
    public Exception? Failure { get; set; }

    /// <inheritdoc />
    public Task<IReadOnlyList<string>> PickFilesAsync(CancellationToken ct = default) =>
        Failure is null ? Task.FromResult(Files) : Task.FromException<IReadOnlyList<string>>(Failure);

    /// <inheritdoc />
    public Task<string?> PickFolderAsync(CancellationToken ct = default) =>
        Failure is null ? Task.FromResult(Folder) : Task.FromException<string?>(Failure);
}
