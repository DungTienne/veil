namespace Veil.Core.Restoration;

/// <summary>The codes of the exact shape <c>[LABEL_n]</c> in a set of files, collected once so that several keys can be compared.</summary>
/// <param name="Files">One entry per path, in the order of the paths.</param>
public sealed record CodeInventory(IReadOnlyList<FileCodeInventory> Files)
{
    /// <summary>Gets every different code of the files that were read.</summary>
    public IReadOnlySet<string> AllCodes
    {
        get
        {
            var all = new HashSet<string>(StringComparer.Ordinal);
            foreach (FileCodeInventory file in Files)
            {
                all.UnionWith(file.Codes);
            }

            return all;
        }
    }
}
