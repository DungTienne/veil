using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Wordprocessing;

namespace Veil.Core.Metadata;

/// <summary>
/// Edits of a tree of WordprocessingML elements that the cleaner makes in more than one place: in a paragraph loaded by
/// the streaming rewrite and in the small parts that are edited as a whole (comments, settings).
/// </summary>
internal static class WordXml
{
    internal const string WordNamespace = "http://schemas.openxmlformats.org/wordprocessingml/2006/main";
    private const string RsidPrefix = "rsid";

    /// <summary>True for a revision id attribute (<c>w:rsidR</c>, <c>w:rsidRPr</c>, <c>w:rsidSect</c>...), which tells which editing session wrote the element.</summary>
    /// <param name="attribute">The attribute.</param>
    public static bool IsRsidAttribute(OpenXmlAttribute attribute) =>
        attribute.NamespaceUri == WordNamespace && attribute.LocalName.StartsWith(RsidPrefix, StringComparison.Ordinal);

    /// <summary>True for the list of revision ids (<c>w:rsids</c>) and the single id of a style (<c>w:rsid</c>).</summary>
    /// <param name="localName">The local name of an element.</param>
    /// <param name="namespaceUri">Its namespace.</param>
    public static bool IsRsidElement(string localName, string namespaceUri) =>
        namespaceUri == WordNamespace && localName is "rsids" or "rsid";

    /// <summary>True for the element of a section that points at its printer settings part (<c>w:printerSettings</c>).</summary>
    /// <param name="localName">The local name of an element.</param>
    /// <param name="namespaceUri">Its namespace.</param>
    public static bool IsPrinterSettings(string localName, string namespaceUri) =>
        namespaceUri == WordNamespace && localName == "printerSettings";

    /// <summary>True for the markers that tie a comment to a range of text.</summary>
    /// <param name="localName">The local name of an element.</param>
    /// <param name="namespaceUri">Its namespace.</param>
    public static bool IsCommentRange(string localName, string namespaceUri) =>
        namespaceUri == WordNamespace && localName is "commentRangeStart" or "commentRangeEnd";

    /// <summary>Removes the revision id attributes and elements of a tree.</summary>
    /// <param name="root">The root of the tree; it is kept, its descendants are searched.</param>
    /// <returns>True when something was removed.</returns>
    public static bool RemoveRsids(OpenXmlElement root)
    {
        bool removed = false;
        foreach (OpenXmlElement element in root.Descendants().Prepend(root).ToList())
        {
            if (element != root && IsRsidElement(element.LocalName, element.NamespaceUri))
            {
                element.Remove();
                removed = true;
                continue;
            }

            foreach (OpenXmlAttribute attribute in element.GetAttributes())
            {
                if (IsRsidAttribute(attribute))
                {
                    element.RemoveAttribute(attribute.LocalName, attribute.NamespaceUri);
                    removed = true;
                }
            }
        }

        return removed;
    }

    /// <summary>
    /// Removes the range markers and references of comments from a tree. A run that held only the reference (the usual case:
    /// the reference sits alone in a run that carries a style) is removed with it.
    /// </summary>
    /// <param name="root">The root of the tree.</param>
    /// <returns>True when something was removed.</returns>
    public static bool RemoveCommentAnchors(OpenXmlElement root)
    {
        bool removed = false;
        foreach (OpenXmlElement element in root.Descendants().Where(element => element is CommentRangeStart or CommentRangeEnd or CommentReference).ToList())
        {
            OpenXmlElement? parent = element.Parent;
            element.Remove();
            removed = true;
            if (element is CommentReference && parent is Run run && run.ChildElements.All(child => child is RunProperties))
            {
                run.Remove();
            }
        }

        return removed;
    }

    /// <summary>Removes the references to printer settings parts from a tree.</summary>
    /// <param name="root">The root of the tree.</param>
    /// <returns>True when something was removed.</returns>
    public static bool RemovePrinterSettings(OpenXmlElement root)
    {
        List<PrinterSettingsReference> references = [.. root.Descendants<PrinterSettingsReference>()];
        foreach (PrinterSettingsReference reference in references)
        {
            reference.Remove();
        }

        return references.Count > 0;
    }
}
