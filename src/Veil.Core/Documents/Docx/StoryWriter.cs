using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Wordprocessing;
using Veil.Core.Documents.Xlsx;
using Veil.Core.Model;

namespace Veil.Core.Documents.Docx;

/// <summary>
/// Rewrites one story (the body, a header, a footnote, a comment, the glossary...) with the approved edits applied, the
/// tracked changes accepted, the copies of edited text in compatibility blocks kept in step and the embedded objects
/// removed. The main document is streamed from the source part to the output part, one top-level paragraph or one table
/// row at a time; the other stories are small and are edited in place in the output package.
/// </summary>
/// <remarks>
/// The numbers that find a paragraph, a table or a drawing object come from <see cref="StoryWalker{TScope, TTable}"/>, the
/// traversal the reader uses too. Every unit (paragraph, row, story root) is first walked, which applies the edits, and then
/// cleaned as a whole, so a row that tracked changes delete is counted by the walk before it disappears. One instance
/// rewrites one story once.
/// </remarks>
internal sealed class StoryWriter : StoryWalker<NoState, NoState>
{
    private readonly StoryEdits? _edits;
    private readonly PartRelationships _relationships;
    private readonly DocxApplyStats _stats;
    private readonly bool _restoreMode;
    private Dictionary<string, string>? _altTexts;

    // A restore copies each edit of a paragraph to the paragraphs of the Fallback branches that repeat its text, by the old text.
    private Dictionary<(DocxContent Content, string Text), ResolvedEdit[]>? _mirror;

    /// <summary>Creates the writer of a story.</summary>
    /// <param name="edits">The edits of the story, or null when it has none.</param>
    /// <param name="relationships">The relationship changes of the part that holds the story (in the output package).</param>
    /// <param name="stats">Collects what the report needs.</param>
    /// <param name="collectSections">True to collect the section properties (headers and footers) while writing.</param>
    /// <param name="restoreMode">
    /// True to leave the tracked changes as they are (a restore); the text of inserted and deleted content is edited in place.
    /// False to accept every tracked change (an export).
    /// </param>
    public StoryWriter(
        StoryEdits? edits, PartRelationships relationships, DocxApplyStats stats, bool collectSections = false, bool restoreMode = false)
        : base(collectSections)
    {
        _edits = edits;
        _relationships = relationships;
        _stats = stats;
        _restoreMode = restoreMode;
    }

    /// <summary>Streams the source main document into the output main document.</summary>
    /// <param name="source">The main document part of the source package.</param>
    /// <param name="output">The same part of the output package; its content is replaced.</param>
    /// <param name="ct">Cancels the operation; checked once per paragraph and per row.</param>
    public void RewriteMainDocument(MainDocumentPart source, MainDocumentPart output, CancellationToken ct)
    {
        Ct = ct;

        using OpenXmlReader reader = OpenXmlReader.Create(source);
        using OpenXmlWriter writer = OpenXmlWriter.Create(output);
        writer.WriteStartDocument(true);

        bool inTable = false;
        while (reader.Read())
        {
            if (reader.IsEndElement)
            {
                if (reader.ElementType == typeof(Table) && inTable)
                {
                    inTable = false;
                    EndTable(default);
                }

                writer.WriteEndElement();
                continue;
            }

            if (!reader.IsStartElement)
            {
                continue;
            }

            Type type = reader.ElementType;
            if (reader.Depth == 0)
            {
                writer.WriteStartElement(reader, reader.Attributes, reader.NamespaceDeclarations);
            }
            else if (type == typeof(Paragraph))
            {
                var paragraph = (Paragraph)reader.LoadCurrentElement()!;
                ProcessParagraph(paragraph, default);
                Finish(paragraph);
                writer.WriteElement(paragraph);
            }
            else if (type == typeof(Table))
            {
                inTable = true;
                BeginTable();
                writer.WriteStartElement(reader);
            }
            else if (type == typeof(TableRow))
            {
                if (!inTable)
                {
                    inTable = true;
                    BeginTable();
                }

                var row = (TableRow)reader.LoadCurrentElement()!;
                ProcessRow(row, default, default);
                if (Finish(row))
                {
                    writer.WriteElement(row);
                }
            }
            else if (type == typeof(SectionProperties))
            {
                var properties = (SectionProperties)reader.LoadCurrentElement()!;
                CollectSection(properties);
                Finish(properties);
                writer.WriteElement(properties);
            }
            else if (type == typeof(TableProperties) || type == typeof(TableGrid))
            {
                // Loaded only to drop the record of a tracked change of the table format.
                OpenXmlElement properties = reader.LoadCurrentElement()!;
                Finish(properties);
                writer.WriteElement(properties);
            }
            else if (type == typeof(AlternateContentFallback))
            {
                // A Fallback between the blocks of the body repeats the paragraphs of the Choice branch (which are edited
                // as they stream past); it is optional, so an export drops it rather than leave it with the old text. A restore
                // drops nothing: the copy gets the same replacements as the paragraphs it repeats.
                if (_restoreMode)
                {
                    OpenXmlElement fallback = reader.LoadCurrentElement()!;
                    UnitFinisher.MirrorFallbacks(fallback, _mirror, altTexts: null);
                    writer.WriteElement(fallback);
                    continue;
                }

                // The skip stops on the end of the compatibility block, which is written here because the loop does not see it.
                reader.Skip();
                if (reader.IsEndElement)
                {
                    writer.WriteEndElement();
                }
            }
            else if (type == typeof(MoveFromRangeStart) || type == typeof(MoveFromRangeEnd)
                || type == typeof(MoveToRangeStart) || type == typeof(MoveToRangeEnd))
            {
                // Markers of a tracked move: loaded to skip them, not written - unless the tracked changes are kept.
                OpenXmlElement marker = reader.LoadCurrentElement()!;
                if (_restoreMode)
                {
                    writer.WriteElement(marker);
                }
            }
            else
            {
                writer.WriteStartElement(reader);
                string text = reader.GetText();
                if (text.Length > 0)
                {
                    writer.WriteString(text);
                }
            }
        }
    }

    /// <summary>Rewrites a story held in memory (a part of the output package), in place.</summary>
    /// <param name="root">The element whose children are the blocks of the story.</param>
    /// <param name="ct">Cancels the operation.</param>
    public void RewriteElement(OpenXmlElement root, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(root);
        Ct = ct;

        WalkBlocks(root, default);
        Finish(root);
    }

    /// <inheritdoc />
    protected override NoState CreateTable(int ordinal) => default;

    /// <inheritdoc />
    protected override void ProcessRow(TableRow row, NoState table, NoState outer)
    {
        Ct.ThrowIfCancellationRequested();

        // The cells are walked whether or not a tracked change deletes them or the row: their paragraphs are numbered.
        var cells = new List<TableCell>();
        CollectCells(row, cells);
        foreach (TableCell cell in cells)
        {
            WalkBlocks(cell, default);
        }
    }

    /// <inheritdoc />
    protected override void ProcessParagraph(Paragraph paragraph, NoState scope)
    {
        int number = NextParagraph(paragraph);
        StoryEdits? edits = _edits is { } all && all.HasParagraph(number) ? all : null;

        // The pieces are only needed to edit.
        ParagraphText text = ParagraphText.Read(paragraph, collectPieces: edits is not null);
        if (edits is not null)
        {
            ApplyTextEdits(edits, number, text);
        }

        foreach (ParagraphDrawing drawing in text.Drawings)
        {
            int ordinal = NextDrawing();
            if (edits is not null)
            {
                ApplyAltTextEdits(edits, number, ordinal, drawing);
            }
        }

        // A text box is a flow of its own; its paragraphs are numbered after the paragraph that holds it.
        foreach (OpenXmlElement textBox in text.TextBoxes)
        {
            WalkBlocks(textBox, default);
        }
    }

    private void ApplyTextEdits(StoryEdits edits, int number, ParagraphText text)
    {
        if (!string.IsNullOrWhiteSpace(text.Text) && edits.TryGet(number, DocxContent.Paragraph, 0, out EditGroup? group))
        {
            ResolvedEdit[] resolved = ResolveAndConsume(group, text.Text.Length);
            ParagraphEditor.ApplyToPieces(text.Text, text.Pieces, resolved);
            RememberForFallbacks(DocxContent.Paragraph, text.Text, resolved);
        }

        // The deleted text goes away with the tracked deletion; its edits are only checked, unless the tracked changes are kept:
        // then the text stays in its deletion and is edited like any other text.
        if (!string.IsNullOrWhiteSpace(text.DeletedText) && edits.TryGet(number, DocxContent.DeletedText, 0, out EditGroup? deletedGroup))
        {
            ResolvedEdit[] resolved = ResolveAndConsume(deletedGroup, text.DeletedText.Length);
            if (_restoreMode)
            {
                ParagraphEditor.ApplyToPieces(text.DeletedText, text.DeletedPieces, resolved);
                RememberForFallbacks(DocxContent.DeletedText, text.DeletedText, resolved);
            }
        }

        foreach (ParagraphField field in text.Fields)
        {
            if (!string.IsNullOrWhiteSpace(field.Code) && edits.TryGet(number, DocxContent.FieldCode, field.Ordinal, out EditGroup? fieldGroup))
            {
                ParagraphEditor.ApplyToPieces(field.Code, field.Pieces, ResolveAndConsume(fieldGroup, field.Code.Length));
            }
        }

        foreach (ParagraphHyperlink link in text.Hyperlinks)
        {
            if (link.RelationshipId is { } relationshipId
                && _relationships.Targets.TryGetValue(relationshipId, out string? target)
                && !string.IsNullOrWhiteSpace(target)
                && edits.TryGet(number, DocxContent.HyperlinkTarget, link.Ordinal, out EditGroup? targetGroup))
            {
                _relationships.ReplaceTarget(relationshipId, TextEdits.Apply(target, ResolveAndConsume(targetGroup, target.Length)));
            }

            if (!string.IsNullOrWhiteSpace(link.Tooltip) && edits.TryGet(number, DocxContent.HyperlinkTooltip, link.Ordinal, out EditGroup? tooltipGroup))
            {
                ParagraphEditor.SetTooltip(link.Element, TextEdits.Apply(link.Tooltip, ResolveAndConsume(tooltipGroup, link.Tooltip.Length)));
            }
        }
    }

    private void ApplyAltTextEdits(StoryEdits edits, int number, int ordinal, ParagraphDrawing drawing)
    {
        if (!string.IsNullOrWhiteSpace(drawing.Description) && edits.TryGet(number, DocxContent.AltDescription, ordinal, out EditGroup? descriptionGroup))
        {
            string newText = TextEdits.Apply(drawing.Description, ResolveAndConsume(descriptionGroup, drawing.Description.Length));
            ParagraphEditor.SetAltText(drawing.Element, isTitle: false, newText);
            (_altTexts ??= [])[drawing.Description] = newText;
        }

        if (!string.IsNullOrWhiteSpace(drawing.Title) && edits.TryGet(number, DocxContent.AltTitle, ordinal, out EditGroup? titleGroup))
        {
            string newText = TextEdits.Apply(drawing.Title, ResolveAndConsume(titleGroup, drawing.Title.Length));
            ParagraphEditor.SetAltText(drawing.Element, isTitle: true, newText);
            (_altTexts ??= [])[drawing.Title] = newText;
        }
    }

    private static ResolvedEdit[] ResolveAndConsume(EditGroup group, int textLength)
    {
        ResolvedEdit[] resolved = group.Resolve(textLength);
        group.Consumed = true;
        return resolved;
    }

    private void RememberForFallbacks(DocxContent content, string text, ResolvedEdit[] edits)
    {
        if (_restoreMode && edits.Length > 0)
        {
            (_mirror ??= [])[(content, text)] = edits;
        }
    }

    // Cleans a walked unit. Embedded objects go first: they may sit in content that the tracked changes remove. A restore does
    // none of this: the objects and the tracked changes stay, and the Fallback copies of edited text only get the same
    // replacements (nothing is removed or rebuilt).
    private bool Finish(OpenXmlElement unit)
    {
        if (_restoreMode)
        {
            UnitFinisher.MirrorFallbacks(unit, _mirror, _altTexts);
            _altTexts = null;
            return true;
        }

        _stats.RemovedEmbeddedObjects += UnitFinisher.RemoveEmbeddedObjects(unit, _relationships);

        (int count, bool kept) = RevisionAcceptor.Accept(unit, _relationships.UsedHyperlinks);
        _stats.AcceptedRevisions += count;
        if (kept)
        {
            UnitFinisher.SyncTextBoxFallbacks(unit, _altTexts);
        }

        _altTexts = null;
        return kept;
    }
}
