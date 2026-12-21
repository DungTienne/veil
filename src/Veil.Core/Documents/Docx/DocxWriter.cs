using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Wordprocessing;
using Veil.Core.Documents.Xlsx;
using Veil.Core.Model;

namespace Veil.Core.Documents.Docx;

/// <summary>
/// Writes a copy of a Word document with the approved edits applied. The source file is opened read-only and only read; its
/// bytes are copied into the output stream and the copy is edited, so the source path is never written.
/// </summary>
/// <remarks>
/// Besides the edits, the copy loses every stored copy of text that an edit could leave behind: deleted text and the
/// records of format changes (every tracked change is accepted), the text-box copies in compatibility blocks, the caches
/// and embedded workbooks of charts, the drawing a SmartArt keeps for older readers, the embedded OLE objects, and the
/// relationships of hyperlinks that are gone. The stories are rewritten in the order <see cref="DocxTextReader"/> reads them.
/// </remarks>
internal static class DocxWriter
{
    /// <summary>Writes the edited copy.</summary>
    /// <param name="source">The source document.</param>
    /// <param name="output">Readable, writable and seekable stream that receives the new document; it is not closed.</param>
    /// <param name="edits">The approved edits.</param>
    /// <param name="restoreMode">True for a restore of an AI file: the tracked changes, the embedded objects, the charts and the hyperlink targets stay as they are, and only the text of the codes changes. False for an export, which cleans them.</param>
    /// <param name="ct">Cancels the operation.</param>
    /// <exception cref="ArgumentException">The source is not a .docx file, the stream cannot be read, written and sought, or an edit is invalid.</exception>
    /// <exception cref="DocumentReadException">The source is encrypted, open elsewhere or damaged.</exception>
    public static DocxApplyReport Apply(DocumentSource source, Stream output, IReadOnlyList<TextEdit> edits, bool restoreMode, CancellationToken ct)
    {
        string path = DocxPackage.GetFilePath(source);
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(edits);
        if (!output.CanRead || !output.CanWrite || !output.CanSeek)
        {
            throw new ArgumentException("The output stream must be readable, writable and seekable.", nameof(output));
        }

        ct.ThrowIfCancellationRequested();
        using DocxPackage package = DocxPackage.Open(source);
        DocxEditIndex index = DocxEditIndex.Build(edits, package.DocumentId);

        XlsxWriter.CopySource(path, output);
        var stats = new DocxApplyStats();
        try
        {
            using var document = WordprocessingDocument.Open(output, true, new OpenSettings { AutoSave = false });
            MainDocumentPart outputMain = document.MainDocumentPart
                ?? throw new DocumentReadException(FileErrorCode.Corrupted, "The file has no document.");
            Rewrite(package.MainPart, outputMain, index, stats, restoreMode, ct);
        }
        catch (Exception ex) when (DocxPackage.IsCorruption(ex))
        {
            throw new DocumentReadException(FileErrorCode.Corrupted, "The file is damaged or is not a valid document.", ex);
        }

        output.Flush();
        output.Position = 0;
        return stats.ToReport();
    }

    private static void Rewrite(
        MainDocumentPart sourceMain, MainDocumentPart main, DocxEditIndex index, DocxApplyStats stats, bool restoreMode, CancellationToken ct)
    {
        var containers = new List<OpenXmlPartContainer> { main };

        var mainRelationships = new PartRelationships(main, restoreMode);
        var body = new StoryWriter(index.For(DocxPart.Body, 0), mainRelationships, stats, collectSections: true, restoreMode: restoreMode);
        body.RewriteMainDocument(sourceMain, main, ct);
        mainRelationships.Commit();

        // The headers and footers are found through the sections of the body.
        foreach ((OpenXmlPart part, bool isHeader, int partIndex) in DocxTextReader.ListHeaderFooters(main, body.Sections))
        {
            containers.Add(part);
            if (part.RootElement is { } root)
            {
                RewriteStory(part, root, index.For(isHeader ? DocxPart.Header : DocxPart.Footer, partIndex), stats, restoreMode, ct);
            }
        }

        if (main.FootnotesPart is { } footnotesPart)
        {
            containers.Add(footnotesPart);
            RewriteNotes(footnotesPart, DocxPart.Footnote, index, stats, restoreMode, ct);
        }

        if (main.EndnotesPart is { } endnotesPart)
        {
            containers.Add(endnotesPart);
            RewriteNotes(endnotesPart, DocxPart.Endnote, index, stats, restoreMode, ct);
        }

        if (main.WordprocessingCommentsPart is { } commentsPart)
        {
            containers.Add(commentsPart);
            RewriteComments(commentsPart, index, stats, restoreMode, ct);
        }

        if (main.GlossaryDocumentPart is { } glossaryPart)
        {
            containers.Add(glossaryPart);
            if (glossaryPart.RootElement is { } root)
            {
                RewriteStory(glossaryPart, root, index.For(DocxPart.Glossary, 0), stats, restoreMode, ct);
            }
        }

        DocxPartsWriter.Write(index, main, containers, stats, restoreMode, ct);
        index.ThrowIfAnyUnconsumed();
    }

    // A part with one story (a header, a footer, the glossary): edited as a tree and saved.
    private static void RewriteStory(
        OpenXmlPart part, OpenXmlPartRootElement root, StoryEdits? edits, DocxApplyStats stats, bool restoreMode, CancellationToken ct)
    {
        var relationships = new PartRelationships(part, restoreMode);
        new StoryWriter(edits, relationships, stats, restoreMode: restoreMode).RewriteElement(root, ct);
        relationships.MarkUsedIn(root);
        relationships.Commit();
        root.Save();
    }

    // A part with many stories (the notes of the document): each story has its own numbering, the relationships are shared.
    private static void RewriteNotes(
        OpenXmlPart notesPart, DocxPart kind, DocxEditIndex index, DocxApplyStats stats, bool restoreMode, CancellationToken ct)
    {
        if (notesPart.RootElement is not { } root)
        {
            return;
        }

        var relationships = new PartRelationships(notesPart, restoreMode);
        foreach ((OpenXmlElement note, int id) in DocxTextReader.ListNotes(root))
        {
            new StoryWriter(index.For(kind, id), relationships, stats, restoreMode: restoreMode).RewriteElement(note, ct);
        }

        relationships.MarkUsedIn(root);
        relationships.Commit();
        root.Save();
    }

    private static void RewriteComments(
        WordprocessingCommentsPart commentsPart, DocxEditIndex index, DocxApplyStats stats, bool restoreMode, CancellationToken ct)
    {
        if (commentsPart.RootElement is not { } root)
        {
            return;
        }

        var relationships = new PartRelationships(commentsPart, restoreMode);
        int ordinal = 0;
        foreach (Comment comment in root.Elements<Comment>())
        {
            new StoryWriter(index.For(DocxPart.Comment, ordinal++), relationships, stats, restoreMode: restoreMode).RewriteElement(comment, ct);
        }

        relationships.MarkUsedIn(root);
        relationships.Commit();
        root.Save();
    }
}
