using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Wordprocessing;

namespace Veil.Core.Metadata;

/// <summary>
/// The rules for a part of a Word document that holds text (the body, a header, a footer, the notes, the styles): the
/// revision ids go, the references of sections to printer settings go, and when comments are removed their anchors go too. Paragraphs are loaded one at a time to remove the
/// anchors that sit inside them.
/// </summary>
/// <param name="removeCommentAnchors">True to remove the range markers and references of comments.</param>
internal sealed class DocxStoryFilter(bool removeCommentAnchors) : StreamFilter
{
    /// <summary>True when the part had revision ids that were removed.</summary>
    public bool RemovedRsids { get; private set; }

    /// <inheritdoc />
    public override bool DropsElement(string localName, string namespaceUri, IReadOnlyList<OpenXmlAttribute> attributes)
    {
        if (WordXml.IsRsidElement(localName, namespaceUri))
        {
            RemovedRsids = true;
            return true;
        }

        // The printer settings parts are removed, so the sections must not point at them any more.
        return WordXml.IsPrinterSettings(localName, namespaceUri) || (removeCommentAnchors && WordXml.IsCommentRange(localName, namespaceUri));
    }

    /// <inheritdoc />
    public override bool IsUnit(Type type) => removeCommentAnchors && type == typeof(Paragraph);

    /// <inheritdoc />
    public override bool CleanUnit(OpenXmlElement unit)
    {
        bool rsids = WordXml.RemoveRsids(unit);
        bool anchors = WordXml.RemoveCommentAnchors(unit);
        bool printers = WordXml.RemovePrinterSettings(unit);
        RemovedRsids |= rsids;
        if (rsids || anchors || printers)
        {
            MarkChanged();
        }

        return true;
    }

    /// <inheritdoc />
    public override AttributeAction MapAttribute(string elementName, OpenXmlAttribute attribute, out OpenXmlAttribute replacement)
    {
        replacement = attribute;
        if (!WordXml.IsRsidAttribute(attribute))
        {
            return AttributeAction.Keep;
        }

        RemovedRsids = true;
        return AttributeAction.Drop;
    }
}
