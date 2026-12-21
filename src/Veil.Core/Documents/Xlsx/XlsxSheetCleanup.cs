using System.Globalization;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Spreadsheet;
using Veil.Core.Metadata;

namespace Veil.Core.Documents.Xlsx;

/// <summary>
/// The hidden-information rules that a worksheet can take while it is written, so the metadata step does not have to stream
/// every sheet a second time: the page setup no longer points at a printer settings part, and, when asked, hidden rows and
/// columns are shown. These are the only copy of the rules; <see cref="XlsxSheetFilter"/> (the streaming rewrite that chart
/// sheets and sheets with a removed note drawing still go through) calls them too, so both paths give the same result.
/// </summary>
/// <param name="RemovePrinterLinks">True to drop the relationship id of the <c>pageSetup</c> (the printer settings part itself goes with the package properties).</param>
/// <param name="Unhide">True to show the hidden rows and columns.</param>
internal sealed record XlsxSheetCleanup(bool RemovePrinterLinks, bool Unhide)
{
    internal const string RelationshipsNamespace = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";

    // The width Excel gives a column that has none of its own; a column that was hidden is stored with width 0.
    private const string DefaultColumnWidth = "9.140625";

    /// <summary>Decides what happens to an attribute of the start tag of an element.</summary>
    /// <param name="elementName">The local name of the element that holds the attribute.</param>
    /// <param name="attribute">The attribute.</param>
    /// <param name="replacement">The attribute to write when the result is <see cref="AttributeAction.Replace"/>.</param>
    /// <param name="shown">True when the attribute marked a row or a column as hidden and goes, so the item is shown now.</param>
    public AttributeAction MapAttribute(string elementName, OpenXmlAttribute attribute, out OpenXmlAttribute replacement, out bool shown)
    {
        replacement = attribute;
        shown = false;
        if (RemovePrinterLinks && elementName == "pageSetup" && attribute.LocalName == "id" && attribute.NamespaceUri == RelationshipsNamespace)
        {
            return AttributeAction.Drop;
        }

        if (!Unhide || elementName is not ("row" or "col") || (attribute.NamespaceUri ?? string.Empty).Length != 0)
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
            shown = attribute.Value is "1" or "true";
            return AttributeAction.Drop;
        }

        return attribute.LocalName == "collapsed" ? AttributeAction.Drop : AttributeAction.Keep;
    }

    /// <summary>
    /// Maps the attributes of a start tag that is written as it is read (a row). Returns null when no attribute changes, which
    /// is nearly always, so the caller writes the tag as it is without building a list.
    /// </summary>
    /// <param name="elementName">The local name of the element.</param>
    /// <param name="attributes">The attributes of the element, in order.</param>
    /// <param name="shownCount">Incremented for every item that was shown.</param>
    /// <returns>The attributes to write, or null when they are the same.</returns>
    public List<OpenXmlAttribute>? MapAttributes(string elementName, IList<OpenXmlAttribute> attributes, ref int shownCount)
    {
        List<OpenXmlAttribute>? mapped = null;
        for (int i = 0; i < attributes.Count; i++)
        {
            AttributeAction action = MapAttribute(elementName, attributes[i], out OpenXmlAttribute replacement, out bool shown);
            if (shown)
            {
                shownCount++;
            }

            if (action == AttributeAction.Keep)
            {
                mapped?.Add(attributes[i]);
                continue;
            }

            if (mapped is null)
            {
                mapped = new List<OpenXmlAttribute>(attributes.Count);
                for (int before = 0; before < i; before++)
                {
                    mapped.Add(attributes[before]);
                }
            }

            if (action == AttributeAction.Replace)
            {
                mapped.Add(replacement);
            }
        }

        return mapped;
    }

    /// <summary>
    /// Applies the rules to an element of the first level of the worksheet that was loaded whole: the columns, the page setup,
    /// and the page setup of each custom view. Anything else is left alone.
    /// </summary>
    /// <param name="element">The loaded element; it is changed in place.</param>
    /// <returns>The number of items that were shown.</returns>
    public int CleanLoaded(OpenXmlElement element)
    {
        int shownCount = 0;
        switch (element)
        {
            case PageSetup:
                CleanElement(element, ref shownCount);
                break;
            case Columns:
                foreach (OpenXmlElement column in element.ChildElements)
                {
                    CleanElement(column, ref shownCount);
                }

                break;
            case CustomSheetViews:
                foreach (PageSetup pageSetup in element.Descendants<PageSetup>())
                {
                    CleanElement(pageSetup, ref shownCount);
                }

                break;
            default:
                break;
        }

        return shownCount;
    }

    // The same rule as for a start tag that is streamed; the attributes of a loaded element are changed in place.
    private void CleanElement(OpenXmlElement element, ref int shownCount)
    {
        IList<OpenXmlAttribute> attributes = element.GetAttributes();
        if (attributes.Count == 0)
        {
            return;
        }

        List<OpenXmlAttribute>? mapped = MapAttributes(element.LocalName, attributes, ref shownCount);
        if (mapped is null)
        {
            return;
        }

        element.ClearAllAttributes();
        foreach (OpenXmlAttribute attribute in mapped)
        {
            element.SetAttribute(attribute);
        }
    }
}
