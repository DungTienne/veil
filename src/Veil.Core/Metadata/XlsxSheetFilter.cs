using System.Globalization;
using DocumentFormat.OpenXml;

namespace Veil.Core.Metadata;

/// <summary>
/// The rules for a worksheet or a chart sheet, streamed: the page setup no longer points at a printer settings part, a
/// legacy drawing whose part was removed (it held only notes) is dropped, and, when asked, hidden rows and columns are shown.
/// </summary>
/// <param name="unhide">True to show the hidden rows and columns.</param>
/// <param name="removedDrawingIds">The relationship ids of the legacy drawing parts that were removed.</param>
internal sealed class XlsxSheetFilter(bool unhide, IReadOnlySet<string> removedDrawingIds) : StreamFilter
{
    internal const string RelationshipsNamespace = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    // The width Excel gives a column that has none of its own; a column that was hidden is stored with width 0.
    private const string DefaultColumnWidth = "9.140625";
    private const string MainNamespace = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";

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
            if (attribute.LocalName == "id" && attribute.NamespaceUri == RelationshipsNamespace)
            {
                return attribute.Value is { } id && removedDrawingIds.Contains(id);
            }
        }

        return false;
    }

    /// <inheritdoc />
    public override AttributeAction MapAttribute(string elementName, OpenXmlAttribute attribute, out OpenXmlAttribute replacement)
    {
        replacement = attribute;
        if (elementName == "pageSetup" && attribute.LocalName == "id" && attribute.NamespaceUri == RelationshipsNamespace)
        {
            return AttributeAction.Drop;
        }

        if (!unhide || elementName is not ("row" or "col") || (attribute.NamespaceUri ?? string.Empty).Length != 0)
        {
            return AttributeAction.Keep;
        }

        // Excel stores a hidden column with width 0, which stays invisible when only the hidden mark goes.
        if (elementName == "col" && attribute.LocalName == "width"
            && double.TryParse(attribute.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out double width) && width <= 0)
        {
            replacement = new OpenXmlAttribute(attribute.LocalName, string.Empty, DefaultColumnWidth);
            return AttributeAction.Replace;
        }

        // A group that was collapsed has its rows hidden; both marks go, so the outline does not claim a state that is no longer true.
        if (attribute.LocalName == "hidden")
        {
            if (attribute.Value is "1" or "true")
            {
                ShownCount++;
            }

            return AttributeAction.Drop;
        }

        return attribute.LocalName == "collapsed" ? AttributeAction.Drop : AttributeAction.Keep;
    }
}
