namespace Veil.Core.Metadata;

/// <summary>A group of hidden information that the metadata cleaner removes; the report counts what it removed per group.</summary>
public enum MetadataCategory
{
    /// <summary>Author and last editor of the file, the authors of comments (replaced by aliases) and the people list.</summary>
    Authors,

    /// <summary>Company and manager.</summary>
    CompanyManager,

    /// <summary>Comments and cell notes, with the parts and anchors that belong to them.</summary>
    Comments,

    /// <summary>Custom document properties and document variables.</summary>
    CustomProperties,

    /// <summary>Sheets, rows and columns that were hidden and are now visible.</summary>
    HiddenSheets,

    /// <summary>The preview picture of the first page.</summary>
    Thumbnail,

    /// <summary>The revision log of a shared workbook, which keeps the old values of cells.</summary>
    RevisionLog,

    /// <summary>Title, subject, keywords, description, category, content status and identifier.</summary>
    DocumentInfo,

    /// <summary>Paths of the template, the hyperlink base, the printer settings and the original location of a workbook.</summary>
    Paths,

    /// <summary>Creation, modification and print dates, editing time, the number of saves and the revision ids (rsid).</summary>
    DatesAndHistory,
}
