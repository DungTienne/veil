using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Wordprocessing;

namespace Veil.Core.Documents.Docx;

/// <summary>An empty scope or table state, for walkers that need neither.</summary>
internal readonly struct NoState;

/// <summary>
/// The traversal that numbers a story: which paragraphs, tables and drawing objects exist and in which order. The reader
/// and the writer both derive from it, so a number the reader reports for a paragraph is the number the writer finds
/// again. Whatever is done with a paragraph or a row is left to the derived class.
/// </summary>
/// <remarks>
/// Paragraphs are numbered in document order, a text box right after the paragraph that holds it; blocks inside content
/// controls, custom XML blocks, the <c>Choice</c> branch of compatibility blocks and the glossary containers are walked as
/// if they were not wrapped; the <c>Fallback</c> branch is not walked. Rows and cells are walked whether or not tracked
/// changes delete them. The walk survives a visit that removes the visited element from its parent.
/// </remarks>
/// <typeparam name="TScope">What the derived class knows about where a paragraph sits (flow, cell, text box...).</typeparam>
/// <typeparam name="TTable">What the derived class keeps about a table while its rows are walked.</typeparam>
internal abstract class StoryWalker<TScope, TTable>
{
    private readonly bool _collectSections;
    private readonly List<List<SectionReference>> _sections = [];
    private int _paragraphCount;
    private int _tableCount;
    private int _drawingCount;

    /// <summary>Creates a walker for one story.</summary>
    /// <param name="collectSections">True to collect the section properties (headers and footers) while walking.</param>
    protected StoryWalker(bool collectSections)
    {
        _collectSections = collectSections;
    }

    /// <summary>The header and footer references of every section met so far, one list per section in document order.</summary>
    public IReadOnlyList<IReadOnlyList<SectionReference>> Sections => _sections;

    /// <summary>Cancels the operation; checked once per paragraph and per row.</summary>
    protected CancellationToken Ct { get; set; }

    /// <summary>Numbers a paragraph; call it once for each paragraph handed to <see cref="ProcessParagraph"/>.</summary>
    /// <param name="paragraph">The paragraph.</param>
    /// <returns>The zero-based number of the paragraph in the story.</returns>
    protected int NextParagraph(Paragraph paragraph)
    {
        Ct.ThrowIfCancellationRequested();

        int number = _paragraphCount++;
        if (_collectSections && paragraph.ParagraphProperties?.GetFirstChild<SectionProperties>() is { } sectionProperties)
        {
            CollectSection(sectionProperties);
        }

        return number;
    }

    /// <summary>Numbers a drawing object; call it once for each drawing object of a paragraph, in order.</summary>
    /// <returns>The zero-based number of the drawing object in the story.</returns>
    protected int NextDrawing() => _drawingCount++;

    /// <summary>Starts a table and numbers it.</summary>
    protected TTable BeginTable() => CreateTable(_tableCount++);

    /// <summary>Creates the state of a table.</summary>
    /// <param name="ordinal">The zero-based number of the table in the story.</param>
    protected abstract TTable CreateTable(int ordinal);

    /// <summary>Called when a table has been walked to its end.</summary>
    /// <param name="scope">The scope the table sits in.</param>
    protected virtual void EndTable(TScope scope)
    {
    }

    /// <summary>Handles a paragraph (call <see cref="NextParagraph"/> first, then walk the text boxes with <see cref="WalkBlocks"/>).</summary>
    /// <param name="paragraph">The paragraph.</param>
    /// <param name="scope">The scope it sits in.</param>
    protected abstract void ProcessParagraph(Paragraph paragraph, TScope scope);

    /// <summary>Handles a table row (walk its cells with <see cref="CollectCells"/> and <see cref="WalkBlocks"/>).</summary>
    /// <param name="row">The row.</param>
    /// <param name="table">The state of its table.</param>
    /// <param name="outer">The scope the table sits in.</param>
    protected abstract void ProcessRow(TableRow row, TTable table, TScope outer);

    /// <summary>
    /// Walks the blocks of a container: paragraphs and tables, also those wrapped in content controls, custom XML blocks,
    /// the Choice branch of compatibility blocks and the glossary containers.
    /// </summary>
    /// <param name="container">The element whose children are blocks.</param>
    /// <param name="scope">The scope of the blocks.</param>
    protected void WalkBlocks(OpenXmlElement container, TScope scope)
    {
        OpenXmlElement? next;
        for (OpenXmlElement? child = container.FirstChild; child is not null; child = next)
        {
            next = child.NextSibling();
            if (child is Paragraph paragraph)
            {
                ProcessParagraph(paragraph, scope);
            }
            else if (child is Table table)
            {
                ProcessTable(table, scope);
            }
            else if (child.LocalName is "sdt" or "sdtContent" or "customXml" or "AlternateContent" or "Choice" or "docParts" or "docPart" or "docPartBody")
            {
                WalkBlocks(child, scope);
            }
        }
    }

    /// <summary>Collects the cells of a row, also those wrapped in content controls and custom XML.</summary>
    /// <param name="parent">The row, or a wrapper inside it.</param>
    /// <param name="cells">Receives the cells in order.</param>
    protected static void CollectCells(OpenXmlElement parent, List<TableCell> cells)
    {
        for (OpenXmlElement? child = parent.FirstChild; child is not null; child = child.NextSibling())
        {
            if (child is TableCell cell)
            {
                cells.Add(cell);
            }
            else if (child.LocalName is "sdt" or "sdtContent" or "customXml")
            {
                CollectCells(child, cells);
            }
        }
    }

    /// <summary>Records the header and footer references of a section.</summary>
    /// <param name="properties">The <c>w:sectPr</c> element.</param>
    protected void CollectSection(SectionProperties properties)
    {
        var references = new List<SectionReference>();
        for (OpenXmlElement? child = properties.FirstChild; child is not null; child = child.NextSibling())
        {
            switch (child)
            {
                case HeaderReference { Id.Value: { } headerId } header:
                    references.Add(new SectionReference(IsHeader: true, GetReferenceType(header.Type?.Value), headerId));
                    break;
                case FooterReference { Id.Value: { } footerId } footer:
                    references.Add(new SectionReference(IsHeader: false, GetReferenceType(footer.Type?.Value), footerId));
                    break;
            }
        }

        _sections.Add(references);
    }

    private void ProcessTable(Table table, TScope scope)
    {
        TTable state = BeginTable();
        WalkRows(table, state, scope);
        EndTable(scope);
    }

    private void WalkRows(OpenXmlElement parent, TTable state, TScope scope)
    {
        OpenXmlElement? next;
        for (OpenXmlElement? child = parent.FirstChild; child is not null; child = next)
        {
            next = child.NextSibling();
            if (child is TableRow row)
            {
                ProcessRow(row, state, scope);
            }
            else if (child.LocalName is "sdt" or "sdtContent" or "customXml")
            {
                WalkRows(child, state, scope);
            }
        }
    }

    private static int GetReferenceType(HeaderFooterValues? type)
    {
        if (type == HeaderFooterValues.First)
        {
            return 1;
        }

        return type == HeaderFooterValues.Even ? 2 : 0;
    }
}
