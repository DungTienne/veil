using DocumentFormat.OpenXml;
using Veil.Core.Documents.Xlsx;

namespace Veil.Core.Metadata;

/// <summary>
/// The rules for a worksheet or a chart sheet, streamed: the page setup no longer points at a printer settings part, a
/// legacy drawing whose part was removed (it held only notes) is dropped, and, when asked, hidden rows and columns are shown.
/// </summary>
/// <param name="unhide">True to show the hidden rows and columns.</param>
/// <param name="removedDrawingIds">The relationship ids of the legacy drawing parts that were removed.</param>
internal sealed class XlsxSheetFilter(bool unhide, IReadOnlySet<string> removedDrawingIds) : StreamFilter
{
    private const string MainNamespace = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";

    private readonly XlsxSheetCleanup _rules = new(RemovePrinterLinks: true, unhide);

    /// <summary>The number of hidden rows and columns that were shown.</summary>
    public int ShownCount { get; private set; }

    /// <inheritdoc />
    public override bool DropsElement(string localName, string namespaceUri, IReadOnlyList<OpenXmlAttribute> attributes)
    {
        // Only the legacy drawing of the notes; the legacyDrawingHF of the header and footer pictures is another element and stays.
        if (removedDrawingIds.Count == 0 || localName != "legacyDrawing" || namespaceUri != MainNamespace)
        {
            return false;
        }

        foreach (OpenXmlAttribute attribute in attributes)
        {
            if (attribute.LocalName == "id" && attribute.NamespaceUri == XlsxSheetCleanup.RelationshipsNamespace)
            {
                return attribute.Value is { } id && removedDrawingIds.Contains(id);
            }
        }

        return false;
    }

    /// <inheritdoc />
    public override AttributeAction MapAttribute(string elementName, OpenXmlAttribute attribute, out OpenXmlAttribute replacement)
    {
        // The rules are the ones a worksheet applies while it is written (XlsxSheetCleanup), so the two paths cannot differ.
        AttributeAction action = _rules.MapAttribute(elementName, attribute, out replacement, out bool shown);
        if (shown)
        {
            ShownCount++;
        }

        return action;
    }
}
