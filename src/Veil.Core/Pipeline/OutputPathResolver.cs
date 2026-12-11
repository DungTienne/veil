using System.Diagnostics.CodeAnalysis;
using Veil.Core.Documents;
using Veil.Core.Profiles;

namespace Veil.Core.Pipeline;

/// <summary>
/// Chooses the path of every new file of an export (F06): the folder by the output mode, the name
/// <c>&lt;name&gt;&lt;suffix&gt;&lt;extension&gt;</c> (an .xls file becomes .xlsx), and a number in brackets (<c>report_cleaned (2).xlsx</c>) when
/// the name is taken on disk or was already given to another file of the same export. It never picks the path of the
/// source file or of a file that exists. Thread-safe: one instance serves one export.
/// </summary>
public sealed class OutputPathResolver
{
    // Gives up on a name after this many numbers; a folder with that many copies is not a normal case.
    private const int MaxNumber = 10_000;

    private readonly OutputFolderMode _mode;
    private readonly string? _customFolder;
    private readonly string _suffix;
    private readonly HashSet<string> _reserved = new(StringComparer.OrdinalIgnoreCase);
    private readonly Lock _gate = new();

    /// <summary>Creates a resolver.</summary>
    /// <param name="mode">Where the new files go.</param>
    /// <param name="customFolder">The folder of <see cref="OutputFolderMode.Custom"/>; null or blank falls back to the subfolder mode.</param>
    /// <param name="fileNameSuffix">Text added after the name of the source file, used as given (not normalized).</param>
    public OutputPathResolver(OutputFolderMode mode, string? customFolder, string fileNameSuffix)
    {
        ArgumentNullException.ThrowIfNull(fileNameSuffix);
        _mode = mode;
        _customFolder = customFolder;
        _suffix = fileNameSuffix;
    }

    /// <summary>Picks the path for the new file of a source file and keeps it from being handed out again.</summary>
    /// <param name="sourcePath">Path of the source file.</param>
    /// <param name="outputPath">The full path to write to when the method returns true.</param>
    /// <param name="error">
    /// Why no path was chosen: <see cref="FileErrorCode.OutputSameAsSource"/> when the name would be the name of the source
    /// file itself (the source is never overwritten), <see cref="FileErrorCode.OutputNotWritable"/> when the name or the folder is
    /// not valid or too many copies exist.
    /// </param>
    /// <returns>True when a path was chosen. The folder is not created and nothing is written.</returns>
    public bool TryReserve(string sourcePath, [NotNullWhen(true)] out string? outputPath, out FileErrorCode? error)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sourcePath);
        outputPath = null;
        error = null;

        if (_suffix.AsSpan().IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
        {
            error = FileErrorCode.OutputNotWritable;
            return false;
        }

        try
        {
            string fullSource = Path.GetFullPath(sourcePath);
            string folder = GetFolder(Path.GetDirectoryName(fullSource) ?? string.Empty);
            string extension = Path.GetExtension(fullSource);
            if (string.Equals(extension, ".xls", StringComparison.OrdinalIgnoreCase))
            {
                extension = ".xlsx";
            }

            string stem = Path.GetFileNameWithoutExtension(fullSource) + _suffix;
            string first = Path.GetFullPath(Path.Combine(folder, stem + extension));
            if (string.Equals(first, fullSource, StringComparison.OrdinalIgnoreCase))
            {
                error = FileErrorCode.OutputSameAsSource;
                return false;
            }

            lock (_gate)
            {
                for (int number = 1; number <= MaxNumber; number++)
                {
                    string candidate = number == 1 ? first : Path.Combine(folder, $"{stem} ({number}){extension}");
                    if (_reserved.Contains(candidate) || File.Exists(candidate) || Directory.Exists(candidate))
                    {
                        continue;
                    }

                    _reserved.Add(candidate);
                    outputPath = candidate;
                    return true;
                }
            }

            error = FileErrorCode.OutputNotWritable;
            return false;
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or IOException)
        {
            // A name or folder that is not valid on this system (also a path that is too long) cannot be written to.
            error = FileErrorCode.OutputNotWritable;
            return false;
        }
    }

    private string GetFolder(string sourceFolder) => _mode switch
    {
        OutputFolderMode.BesideSource => sourceFolder,
        OutputFolderMode.Custom when !string.IsNullOrWhiteSpace(_customFolder) => Path.GetFullPath(_customFolder),
        _ => Path.Combine(sourceFolder, AppSettings.OutputSubfolderName),
    };
}
