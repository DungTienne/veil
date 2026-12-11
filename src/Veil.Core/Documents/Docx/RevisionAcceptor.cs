using DocumentFormat.OpenXml;

namespace Veil.Core.Documents.Docx;

/// <summary>
/// Accepts every tracked change in a piece of a Word story, in place: inserted content becomes normal content, deleted
/// content and the marks of changed formatting are removed. The output of the writer holds no tracked change, so no
/// deleted text survives in it.
/// </summary>
/// <remarks>
/// <para>
/// Inserted (<c>w:ins</c>, <c>w:moveTo</c>) content is unwrapped; deleted (<c>w:del</c>, <c>w:moveFrom</c>) content and
/// stray <c>w:delText</c> / <c>w:delInstrText</c> nodes are removed; every <c>*PrChange</c> element (formatting before the
/// change) is removed; a row with a tracked deletion (<c>w:trPr/w:del</c>) and a cell with one (<c>w:cellDel</c>) are
/// removed whole; the markers of tracked insertions and deletions in the properties of paragraph marks, rows and cells are
/// removed; the range markers of tracked moves are removed. A deleted paragraph mark only loses its mark: the paragraph
/// stays separate from the next one (Word would merge them), a known limitation.
/// </para>
/// <para>
/// The walk goes by element name, not by SDK class, so it also reaches elements the SDK loads as unknown (below
/// <c>w:smartTag</c>). The <c>mc:Fallback</c> branch of a compatibility block is cleaned too but not counted: it repeats
/// the revisions of the <c>mc:Choice</c> branch.
/// </para>
/// </remarks>
internal static class RevisionAcceptor
{
    private const string WordNamespace = "http://schemas.openxmlformats.org/wordprocessingml/2006/main";
    private const string CompatibilityNamespace = "http://schemas.openxmlformats.org/markup-compatibility/2006";

    /// <summary>Accepts the tracked changes below an element; the element itself is only removed when it is a deleted row.</summary>
    /// <param name="unit">A paragraph, a row, a story root or any other element.</param>
    /// <param name="hyperlinkIds">Receives the relationship ids of the hyperlinks that remain, or null.</param>
    /// <returns>The number of tracked-change elements accepted, and false in <c>Kept</c> when the unit is a deleted row that must not be written.</returns>
    public static (int Count, bool Kept) Accept(OpenXmlElement unit, ISet<string>? hyperlinkIds)
    {
        ArgumentNullException.ThrowIfNull(unit);

        if (unit.LocalName == "tr" && IsDeletedRow(unit))
        {
            return (1, false);
        }

        int count = 0;
        AcceptChildren(unit, counting: true, hyperlinkIds, ref count);
        return (count, true);
    }

    private static void AcceptChildren(OpenXmlElement parent, bool counting, ISet<string>? hyperlinkIds, ref int count)
    {
        OpenXmlElement? next;
        for (OpenXmlElement? child = parent.FirstChild; child is not null; child = next)
        {
            next = child.NextSibling();
            Visit(child, parent, counting, hyperlinkIds, ref count);
        }
    }

    private static void Visit(OpenXmlElement element, OpenXmlElement parent, bool counting, ISet<string>? hyperlinkIds, ref int count)
    {
        switch (element.LocalName)
        {
            case "ins" or "moveTo" when IsWord(element):
                if (IsMarkerParent(parent))
                {
                    Remove(element, counting, ref count);
                }
                else
                {
                    AcceptChildren(element, counting, hyperlinkIds, ref count);
                    Unwrap(element);
                    Count(counting, ref count);
                }

                return;
            case "del" or "moveFrom" when IsWord(element):
                Remove(element, counting, ref count);
                return;
            case "rPrChange" or "pPrChange" or "sectPrChange" or "tblPrChange" or "tblPrExChange" or "trPrChange"
                or "tcPrChange" or "tblGridChange" or "numberingChange" or "cellIns" or "cellDel" or "cellMerge"
                when IsWord(element):
                Remove(element, counting, ref count);
                return;
            case "moveFromRangeStart" or "moveFromRangeEnd" or "moveToRangeStart" or "moveToRangeEnd" or "delText" or "delInstrText"
                or "customXmlInsRangeStart" or "customXmlInsRangeEnd" or "customXmlDelRangeStart" or "customXmlDelRangeEnd"
                or "customXmlMoveFromRangeStart" or "customXmlMoveFromRangeEnd" or "customXmlMoveToRangeStart" or "customXmlMoveToRangeEnd"
                when IsWord(element):
                element.Remove();
                return;
            case "tr" when IsWord(element) && IsDeletedRow(element):
            case "tc" when IsWord(element) && HasChild(element, "tcPr", "cellDel"):
                Remove(element, counting, ref count);
                return;
            case "hyperlink" when hyperlinkIds is not null && IsWord(element):
                if (ParagraphText.GetAttribute(element, "id", ParagraphText.RelationshipsNamespace) is { } relationshipId)
                {
                    hyperlinkIds.Add(relationshipId);
                }

                break;
            case "Fallback" when element.NamespaceUri == CompatibilityNamespace:
                counting = false;
                break;
        }

        if (element.HasChildren)
        {
            AcceptChildren(element, counting, hyperlinkIds, ref count);
        }
    }

    private static bool IsWord(OpenXmlElement element) => element.NamespaceUri == WordNamespace;

    // In these properties a w:ins or w:del is the mark of a tracked change, with no content.
    private static bool IsMarkerParent(OpenXmlElement parent) => parent.LocalName is "rPr" or "trPr" or "numPr" or "tcPr";

    private static bool IsDeletedRow(OpenXmlElement row) => HasChild(row, "trPr", "del");

    private static bool HasChild(OpenXmlElement element, string propertiesName, string markName)
    {
        for (OpenXmlElement? child = element.FirstChild; child is not null; child = child.NextSibling())
        {
            if (child.LocalName != propertiesName)
            {
                continue;
            }

            for (OpenXmlElement? mark = child.FirstChild; mark is not null; mark = mark.NextSibling())
            {
                if (mark.LocalName == markName)
                {
                    return true;
                }
            }
        }

        return false;
    }

    private static void Remove(OpenXmlElement element, bool counting, ref int count)
    {
        element.Remove();
        Count(counting, ref count);
    }

    private static void Count(bool counting, ref int count)
    {
        if (counting)
        {
            count++;
        }
    }

    // Moves the children of a wrapper in front of it, then removes the empty wrapper.
    private static void Unwrap(OpenXmlElement wrapper)
    {
        OpenXmlElement? child;
        while ((child = wrapper.FirstChild) is not null)
        {
            child.Remove();
            wrapper.InsertBeforeSelf(child);
        }

        wrapper.Remove();
    }
}
