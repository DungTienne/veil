namespace Veil.Core.Metadata;

/// <summary>Which hidden information to remove from an exported file.</summary>
/// <param name="Enabled">
/// The master switch. When off, only the preview picture (and, in a workbook, the revision log) is removed, because they
/// hold the original data that the redaction did not touch. When on, the items that are always removed are removed too.
/// </param>
/// <param name="Authors">Author and last editor; the authors of the comments that stay become "Tác giả 1", "Tác giả 2"...</param>
/// <param name="CompanyManager">Company and manager.</param>
/// <param name="Comments">Comments and cell notes.</param>
/// <param name="CustomProperties">Custom document properties and document variables.</param>
/// <param name="UnhideSheets">Hidden sheets, rows and columns become visible (workbooks only); no data is removed.</param>
public sealed record MetadataOptions(
    bool Enabled = true,
    bool Authors = true,
    bool CompanyManager = true,
    bool Comments = true,
    bool CustomProperties = false,
    bool UnhideSheets = false)
{
    /// <summary>The defaults of the export screen: the master switch and the first three items on.</summary>
    public static MetadataOptions Default { get; } = new();
}
