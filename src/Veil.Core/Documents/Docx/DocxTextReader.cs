using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Wordprocessing;
using Veil.Core.Model;

namespace Veil.Core.Documents.Docx;

/// <summary>
/// Reads every text of an open Word package in a fixed order: the body, the headers and footers, the footnotes and
/// endnotes, the comments, the glossary, then the charts, SmartArt graphics and custom XML parts.
/// </summary>
internal static class DocxTextReader
{
    /// <summary>Streams the segments of the document.</summary>
    /// <param name="package">The open package.</param>
    /// <param name="ct">Cancels the operation.</param>
    public static IEnumerable<TextSegment> Read(DocxPackage package, CancellationToken ct)
    {
        string documentId = package.DocumentId;
        MainDocumentPart main = package.MainPart;
        var containers = new List<OpenXmlPartContainer> { main };

        var body = new StoryReader(documentId, DocxPart.Body, 0, StoryReader.LoadExternalTargets(main), collectSections: true);
        foreach (TextSegment segment in body.ReadMainDocument(main, ct))
        {
            yield return segment;
        }

        // The headers and footers are found through the sections of the body.
        foreach ((OpenXmlPart part, bool isHeader, int partIndex) in ListHeaderFooters(main, body.Sections))
        {
            containers.Add(part);
            ct.ThrowIfCancellationRequested();
            var story = new StoryReader(documentId, isHeader ? DocxPart.Header : DocxPart.Footer, partIndex, StoryReader.LoadExternalTargets(part));
            if (part.RootElement is { } root)
            {
                foreach (TextSegment segment in story.ReadElement(root, ct))
                {
                    yield return segment;
                }
            }
        }

        if (main.FootnotesPart is { } footnotesPart)
        {
            containers.Add(footnotesPart);
            foreach (TextSegment segment in ReadNotes(documentId, DocxPart.Footnote, footnotesPart, ct))
            {
                yield return segment;
            }
        }

        if (main.EndnotesPart is { } endnotesPart)
        {
            containers.Add(endnotesPart);
            foreach (TextSegment segment in ReadNotes(documentId, DocxPart.Endnote, endnotesPart, ct))
            {
                yield return segment;
            }
        }

        if (main.WordprocessingCommentsPart is { } commentsPart)
        {
            containers.Add(commentsPart);
            foreach (TextSegment segment in ReadComments(documentId, commentsPart, ct))
            {
                yield return segment;
            }
        }

        if (main.GlossaryDocumentPart is { } glossaryPart)
        {
            containers.Add(glossaryPart);
            if (glossaryPart.RootElement is { } root)
            {
                var story = new StoryReader(documentId, DocxPart.Glossary, 0, StoryReader.LoadExternalTargets(glossaryPart));
                foreach (TextSegment segment in story.ReadElement(root, ct))
                {
                    yield return segment;
                }
            }
        }

        foreach (TextSegment segment in EmbeddedPartReader.ReadCharts(documentId, containers, ct))
        {
            yield return segment;
        }

        foreach (TextSegment segment in EmbeddedPartReader.ReadSmartArt(documentId, containers, ct))
        {
            yield return segment;
        }

        foreach (TextSegment segment in EmbeddedPartReader.ReadCustomXml(documentId, main, ct))
        {
            yield return segment;
        }
    }

    // Header and footer parts in the order the sections reference them, each part once; a part that no section
    // references comes last (its text is still in the file), numbered after the sections.
    internal static List<(OpenXmlPart Part, bool IsHeader, int PartIndex)> ListHeaderFooters(
        MainDocumentPart main, IReadOnlyList<IReadOnlyList<SectionReference>> sections)
    {
        var list = new List<(OpenXmlPart, bool, int)>();
        var seen = new HashSet<Uri>();
        for (int section = 0; section < sections.Count; section++)
        {
            foreach (SectionReference reference in sections[section])
            {
                if (main.TryGetPartById(reference.RelationshipId, out OpenXmlPart? part)
                    && part is HeaderPart or FooterPart
                    && seen.Add(part.Uri))
                {
                    list.Add((part, reference.IsHeader, (3 * section) + reference.Type));
                }
            }
        }

        int orphan = 0;
        foreach (HeaderPart header in main.HeaderParts)
        {
            if (seen.Add(header.Uri))
            {
                list.Add((header, true, (3 * sections.Count) + orphan++));
            }
        }

        foreach (FooterPart footer in main.FooterParts)
        {
            if (seen.Add(footer.Uri))
            {
                list.Add((footer, false, (3 * sections.Count) + orphan++));
            }
        }

        return list;
    }

    private static IEnumerable<TextSegment> ReadNotes(string documentId, DocxPart kind, OpenXmlPart notesPart, CancellationToken ct)
    {
        if (notesPart.RootElement is not { } root)
        {
            yield break;
        }

        Dictionary<string, string> targets = StoryReader.LoadExternalTargets(notesPart);
        foreach ((OpenXmlElement note, int id) in ListNotes(root))
        {
            var story = new StoryReader(documentId, kind, id, targets);
            foreach (TextSegment segment in story.ReadElement(note, ct))
            {
                yield return segment;
            }
        }
    }

    /// <summary>The notes of a footnotes or endnotes part that hold text of the author, with their ids (separators are left out).</summary>
    /// <param name="root">The root element of the part.</param>
    internal static List<(OpenXmlElement Note, int Id)> ListNotes(OpenXmlElement root)
    {
        var notes = new List<(OpenXmlElement, int)>();
        foreach (OpenXmlElement note in root.ChildElements)
        {
            FootnoteEndnoteValues? type;
            int id;
            switch (note)
            {
                case Footnote footnote:
                    type = footnote.Type?.Value;
                    id = ToId(footnote.Id?.Value);
                    break;
                case Endnote endnote:
                    type = endnote.Type?.Value;
                    id = ToId(endnote.Id?.Value);
                    break;
                default:
                    continue;
            }

            // Separators hold no text of the author.
            if (type == FootnoteEndnoteValues.Separator || type == FootnoteEndnoteValues.ContinuationSeparator)
            {
                continue;
            }

            notes.Add((note, id));
        }

        return notes;
    }

    internal static int ToId(long? value) => (int)Math.Clamp(value ?? 0, int.MinValue, int.MaxValue);

    private static IEnumerable<TextSegment> ReadComments(string documentId, WordprocessingCommentsPart commentsPart, CancellationToken ct)
    {
        if (commentsPart.RootElement is not { } root)
        {
            yield break;
        }

        Dictionary<string, string> targets = StoryReader.LoadExternalTargets(commentsPart);
        int ordinal = 0;
        foreach (Comment comment in root.Elements<Comment>())
        {
            var story = new StoryReader(documentId, DocxPart.Comment, ordinal++, targets);
            foreach (TextSegment segment in story.ReadElement(comment, ct))
            {
                yield return segment;
            }
        }
    }
}
