using Veil.Core.Documents;
using Veil.Core.Profiles;

namespace Veil.Core.Pipeline;

/// <summary>
/// Turns the files and folders a user dropped or picked into the list of files to scan (F01): folders are walked
/// including their subfolders, unsupported and duplicate files are left out and counted. Only reads names and attributes
/// from the disk, never file content. It does blocking I/O, so call it from a background thread.
/// </summary>
/// <remarks>
/// <para>
/// Left out silently, in files and folders alike: Office temp files (<c>~$*</c>) and paths that do not exist or cannot be
/// made absolute. Inside a folder also left out: hidden and system files and subfolders, subfolders named
/// <see cref="AppSettings.OutputSubfolderName"/> (the cleaned copies of an earlier run), subfolders that are symbolic links
/// or junctions (they could loop), and files that are not docx, xlsx or xls. A folder named directly is always walked, even
/// if it is hidden or named like the output folder, because the user chose it; a file named directly is accepted even if
/// it is hidden.
/// </para>
/// <para>
/// Plain text (.txt) is not accepted although the Core can read it: the file screens work with documents only.
/// </para>
/// </remarks>
public static class InputFileCollector
{
    private static readonly EnumerationOptions _entryOptions = new()
    {
        RecurseSubdirectories = false,
        IgnoreInaccessible = true,
        AttributesToSkip = FileAttributes.Hidden | FileAttributes.System,
    };

    /// <summary>Collects the files to scan from the given paths.</summary>
    /// <param name="paths">Files and folders; anything that does not exist is ignored.</param>
    /// <param name="existing">Full paths already in the list; matched without regard to case.</param>
    /// <returns>The new files, the unsupported extensions and the number of duplicates.</returns>
    public static CollectedInputFiles Collect(IEnumerable<string> paths, IReadOnlySet<string> existing)
    {
        ArgumentNullException.ThrowIfNull(paths);
        ArgumentNullException.ThrowIfNull(existing);

        var state = new CollectState(existing);
        foreach (string path in paths)
        {
            string? fullPath = GetFullPathOrNull(path);
            if (fullPath is null)
            {
                continue;
            }

            if (Directory.Exists(fullPath))
            {
                WalkFolder(fullPath, state);
            }
            else if (File.Exists(fullPath))
            {
                AddExplicitFile(fullPath, state);
            }
        }

        return new CollectedInputFiles(state.Accepted, state.UnsupportedExtensions, state.UnsupportedCount, state.DuplicateCount);
    }

    private static string? GetFullPathOrNull(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return null;
        }

        try
        {
            return Path.GetFullPath(path);
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            // A path that cannot be made absolute cannot name an existing file.
            return null;
        }
    }

    private static bool IsOfficeTempFile(string fileName) => fileName.StartsWith("~$", StringComparison.Ordinal);

    private static void AddExplicitFile(string fullPath, CollectState state)
    {
        string fileName = Path.GetFileName(fullPath);
        if (IsOfficeTempFile(fileName))
        {
            return;
        }

        if (IsSupported(fullPath))
        {
            state.AddAccepted(fullPath);
            return;
        }

        state.AddUnsupported(fullPath, Path.GetExtension(fullPath).ToLowerInvariant());
    }

    private static bool IsSupported(string path) => DocumentSource.TryGetType(path, out DocumentType type) && type != DocumentType.PlainText;

    // Files of a folder first, then its subfolders, each by name; depth first so a subfolder's files stay together.
    private static void WalkFolder(string root, CollectState state)
    {
        var pending = new Stack<string>();
        pending.Push(root);
        while (pending.Count > 0)
        {
            var folder = new DirectoryInfo(pending.Pop());
            try
            {
                List<string> files = [];
                foreach (FileInfo file in folder.EnumerateFiles("*", _entryOptions))
                {
                    if (!IsOfficeTempFile(file.Name) && IsSupported(file.Name))
                    {
                        files.Add(file.FullName);
                    }
                }

                files.Sort(StringComparer.OrdinalIgnoreCase);
                foreach (string file in files)
                {
                    state.AddAccepted(file);
                }

                List<string> subfolders = [];
                foreach (DirectoryInfo subfolder in folder.EnumerateDirectories("*", _entryOptions))
                {
                    if (!string.Equals(subfolder.Name, AppSettings.OutputSubfolderName, StringComparison.OrdinalIgnoreCase)
                        && subfolder.LinkTarget is null)
                    {
                        subfolders.Add(subfolder.FullName);
                    }
                }

                subfolders.Sort(StringComparer.OrdinalIgnoreCase);

                // The stack pops the last pushed first, so push in reverse to visit in name order.
                for (int i = subfolders.Count - 1; i >= 0; i--)
                {
                    pending.Push(subfolders[i]);
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // A folder that vanished or cannot be read is skipped; the rest of the walk goes on.
            }
        }
    }

    private sealed class CollectState(IReadOnlySet<string> existing)
    {
        // Own case-insensitive set: the caller's set may compare differently, and it is not changed here.
        private readonly HashSet<string> _seen = new(existing, StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> _unsupportedSeen = new(StringComparer.Ordinal);
        private readonly HashSet<string> _unsupportedPaths = new(StringComparer.OrdinalIgnoreCase);

        public List<string> Accepted { get; } = [];

        public List<string> UnsupportedExtensions { get; } = [];

        public int UnsupportedCount { get; private set; }

        public int DuplicateCount { get; private set; }

        public void AddAccepted(string fullPath)
        {
            if (_seen.Add(fullPath))
            {
                Accepted.Add(fullPath);
            }
            else
            {
                DuplicateCount++;
            }
        }

        public void AddUnsupported(string fullPath, string extension)
        {
            if (_unsupportedPaths.Add(fullPath))
            {
                UnsupportedCount++;
            }

            if (_unsupportedSeen.Add(extension))
            {
                UnsupportedExtensions.Add(extension);
            }
        }
    }
}
