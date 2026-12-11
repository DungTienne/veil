using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Wordprocessing;

namespace Veil.Core.Documents.Docx;

/// <summary>
/// The clean-up of a piece of a story after its paragraphs were edited and its tracked changes accepted: the copies of
/// the edited text that Word keeps for old readers, and the embedded objects.
/// </summary>
internal static class UnitFinisher
{
    private const string CompatibilityNamespace = "http://schemas.openxmlformats.org/markup-compatibility/2006";
    private const string OfficeNamespace = "urn:schemas-microsoft-com:office:office";

    /// <summary>
    /// Gives the <c>mc:Fallback</c> branch of each compatibility block the content of the <c>mc:Choice</c> branch. The
    /// Fallback of a text box is a VML copy of the DrawingML shape and repeats its paragraphs; the reader and the editor
    /// only work on the Choice branch, so without this the old text would stay in the Fallback.
    /// </summary>
    /// <param name="unit">The element to clean.</param>
    /// <param name="altTexts">Old and new alternative text of the edited drawing objects, or null; copies in a Fallback follow.</param>
    public static void SyncTextBoxFallbacks(OpenXmlElement unit, Dictionary<string, string>? altTexts)
    {
        List<OpenXmlElement>? blocks = null;
        FindBlocks(unit, ref blocks);
        if (blocks is null)
        {
            return;
        }

        // Later blocks first: a block nested in the Choice of another is then clean before it is copied.
        for (int i = blocks.Count - 1; i >= 0; i--)
        {
            SyncBlock(blocks[i], altTexts);
        }
    }

    /// <summary>
    /// Removes the <c>o:OLEObject</c> elements below an element (the picture of the object stays) and notes the
    /// relationship of each, whose part holds the embedded file.
    /// </summary>
    /// <param name="unit">The element to clean.</param>
    /// <param name="relationships">Receives the relationship ids to remove.</param>
    /// <returns>The number of objects removed.</returns>
    public static int RemoveEmbeddedObjects(OpenXmlElement unit, PartRelationships relationships)
    {
        List<OpenXmlElement>? objects = null;
        FindObjects(unit, ref objects);
        if (objects is null)
        {
            return 0;
        }

        foreach (OpenXmlElement oleObject in objects)
        {
            if (ParagraphText.GetAttribute(oleObject, "id", ParagraphText.RelationshipsNamespace) is { } id)
            {
                relationships.RemoveObject(id);
            }

            oleObject.Remove();
        }

        return objects.Count;
    }

    private static void FindBlocks(OpenXmlElement element, ref List<OpenXmlElement>? blocks)
    {
        if (element.LocalName == "AlternateContent" && element.NamespaceUri == CompatibilityNamespace)
        {
            (blocks ??= []).Add(element);
        }

        for (OpenXmlElement? child = element.FirstChild; child is not null; child = child.NextSibling())
        {
            if (child.HasChildren)
            {
                FindBlocks(child, ref blocks);
            }
        }
    }

    private static void FindObjects(OpenXmlElement element, ref List<OpenXmlElement>? objects)
    {
        for (OpenXmlElement? child = element.FirstChild; child is not null; child = child.NextSibling())
        {
            if (child.LocalName == "OLEObject" && child.NamespaceUri == OfficeNamespace)
            {
                (objects ??= []).Add(child);
            }
            else if (child.HasChildren)
            {
                FindObjects(child, ref objects);
            }
        }
    }

    private static void SyncBlock(OpenXmlElement block, Dictionary<string, string>? altTexts)
    {
        OpenXmlElement? choice = null;
        OpenXmlElement? fallback = null;
        for (OpenXmlElement? child = block.FirstChild; child is not null; child = child.NextSibling())
        {
            if (child.LocalName == "Choice" && choice is null)
            {
                choice = child;
            }
            else if (child.LocalName == "Fallback")
            {
                fallback = child;
            }
        }

        if (choice is null || fallback is null)
        {
            return;
        }

        // A block of paragraphs or tables (not a drawing) repeats the whole Choice branch: it takes the cleaned copy.
        if (HoldsBlocks(fallback))
        {
            fallback.RemoveAllChildren();
            for (OpenXmlElement? child = choice.FirstChild; child is not null; child = child.NextSibling())
            {
                fallback.AppendChild(child.CloneNode(deep: true));
            }

            return;
        }

        var choiceBoxes = new List<OpenXmlElement>();
        var fallbackBoxes = new List<OpenXmlElement>();
        FindTextBoxes(choice, choiceBoxes);
        FindTextBoxes(fallback, fallbackBoxes);

        if (fallbackBoxes.Count > 0 && fallbackBoxes.Count != choiceBoxes.Count)
        {
            // The branches do not describe the same boxes, so the old text cannot be replaced box by box: drop the
            // copy. The branch is optional; readers that need it are rare and take the Choice branch anyway.
            fallback.Remove();
            return;
        }

        for (int i = 0; i < fallbackBoxes.Count; i++)
        {
            OpenXmlElement target = fallbackBoxes[i];
            target.RemoveAllChildren();
            for (OpenXmlElement? child = choiceBoxes[i].FirstChild; child is not null; child = child.NextSibling())
            {
                target.AppendChild(child.CloneNode(deep: true));
            }
        }

        if (altTexts is not null)
        {
            MirrorAltText(fallback, altTexts);
        }
    }

    private static bool HoldsBlocks(OpenXmlElement branch)
    {
        for (OpenXmlElement? child = branch.FirstChild; child is not null; child = child.NextSibling())
        {
            if (child is Paragraph or Table)
            {
                return true;
            }
        }

        return false;
    }

    // The text boxes of a branch, not those nested in another text box (they come along with it).
    private static void FindTextBoxes(OpenXmlElement element, List<OpenXmlElement> boxes)
    {
        for (OpenXmlElement? child = element.FirstChild; child is not null; child = child.NextSibling())
        {
            if (child.LocalName == "txbxContent")
            {
                boxes.Add(child);
            }
            else if (child.HasChildren)
            {
                FindTextBoxes(child, boxes);
            }
        }
    }

    // The VML copy of a drawing keeps its alternative text in the alt (and title) attribute.
    private static void MirrorAltText(OpenXmlElement element, Dictionary<string, string> altTexts)
    {
        for (OpenXmlElement? child = element.FirstChild; child is not null; child = child.NextSibling())
        {
            if (child.LocalName == "txbxContent")
            {
                continue;
            }

            if (child.HasAttributes)
            {
                foreach (OpenXmlAttribute attribute in child.GetAttributes().ToArray())
                {
                    if (attribute.LocalName is "alt" or "title" && altTexts.TryGetValue(attribute.Value ?? string.Empty, out string? replacement))
                    {
                        child.SetAttribute(new OpenXmlAttribute(attribute.Prefix, attribute.LocalName, attribute.NamespaceUri, replacement));
                    }
                }
            }

            if (child.HasChildren)
            {
                MirrorAltText(child, altTexts);
            }
        }
    }
}
