namespace Veil.Core.Pipeline;

/// <summary>What <see cref="InputFileCollector.Collect"/> found in the files and folders the user gave.</summary>
/// <param name="Accepted">
/// Full paths of the new files to scan (docx, xlsx, xls), in a stable order: the order of the input, and inside a folder
/// the files by name and then the subfolders by name.
/// </param>
/// <param name="UnsupportedExtensions">
/// The distinct extensions (lowercase, with the dot, for example <c>.pdf</c>) of the files the user named directly that
/// cannot be scanned, in the order first seen; an empty string stands for a file without an extension. Files found inside
/// a folder are not counted here.
/// </param>
/// <param name="UnsupportedCount">
/// How many files the user named directly that cannot be scanned (a file named twice counts once). Files found inside a
/// folder are not counted.
/// </param>
/// <param name="DuplicateCount">How many supported files were left out because they are already in the list or came twice.</param>
public sealed record CollectedInputFiles(
    IReadOnlyList<string> Accepted,
    IReadOnlyList<string> UnsupportedExtensions,
    int UnsupportedCount,
    int DuplicateCount);
