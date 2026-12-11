using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Wordprocessing;
using Veil.Core.Model;

namespace Veil.Core.Documents.Docx;

/// <summary>One <c>w:headerReference</c> or <c>w:footerReference</c> of a section.</summary>
/// <param name="IsHeader">True for a header, false for a footer.</param>
/// <param name="Type">0 for the default part, 1 for the first-page part, 2 for the even-page part.</param>
/// <param name="RelationshipId">Relationship id of the header or footer part.</param>
internal readonly record struct SectionReference(bool IsHeader, int Type, string RelationshipId);

/// <summary>
/// Reads the text of one story (the body, a header, a footnote, a comment, the glossary...) paragraph by paragraph.
/// The main document is streamed: only one top-level paragraph, or one table row, is loaded at a time. Small parts are
/// read from their DOM with the same code. One instance reads one story once.
/// </summary>
/// <remarks>
/// A paragraph yields up to seven kinds of segments (see <see cref="DocxContent"/>). Paragraphs of text boxes follow the
/// paragraph that holds the text box. A table row is read as a whole so that the segments of its cells can carry the
/// values of the row (<see cref="TextSegment.Row"/>); the header of a table is described on <see cref="TableHeaderTracker"/>.
/// The context of a paragraph outside a table is the previous paragraph of the same flow (the story, or the text box)
/// when it is short; the context of a paragraph in a table is the header of its column, below the header row only.
/// The numbering of paragraphs, tables and drawing objects is done by <see cref="StoryWalker{TScope, TTable}"/>, which
/// the writer shares.
/// </remarks>
internal sealed class StoryReader : StoryWalker<StoryReader.Scope, StoryReader.TableState>
{
    private const int MaxContextLength = 50;

    private readonly string _documentId;
    private readonly DocxPart _part;
    private readonly int _partIndex;
    private readonly IReadOnlyDictionary<string, string> _externalTargets;

    /// <summary>Creates a reader for a story.</summary>
    /// <param name="documentId">Id used in the locations.</param>
    /// <param name="part">The kind of story.</param>
    /// <param name="partIndex">The story number, as documented on <see cref="DocxLocation"/>.</param>
    /// <param name="externalTargets">The scanned external hyperlink targets of the part, by relationship id.</param>
    /// <param name="collectSections">True to collect the section properties (headers and footers) while reading.</param>
    public StoryReader(
        string documentId, DocxPart part, int partIndex, IReadOnlyDictionary<string, string> externalTargets, bool collectSections = false)
        : base(collectSections)
    {
        _documentId = documentId;
        _part = part;
        _partIndex = partIndex;
        _externalTargets = externalTargets;
    }

    /// <summary>The scanned external hyperlink targets of a part (mailto:, tel:, http:, https:), by relationship id.</summary>
    /// <param name="part">Any part.</param>
    public static Dictionary<string, string> LoadExternalTargets(OpenXmlPartContainer part)
    {
        ArgumentNullException.ThrowIfNull(part);

        var targets = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (HyperlinkRelationship relationship in part.HyperlinkRelationships)
        {
            string target = relationship.Uri.OriginalString;
            if (relationship.IsExternal && Xlsx.HyperlinkTargets.IsScanned(target))
            {
                targets[relationship.Id] = target;
            }
        }

        return targets;
    }

    /// <summary>Streams the segments of the main document.</summary>
    /// <param name="part">The main document part.</param>
    /// <param name="ct">Cancels the operation; checked once per paragraph and per row.</param>
    public IEnumerable<TextSegment> ReadMainDocument(MainDocumentPart part, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(part);
        Ct = ct;

        var pending = new List<PendingSegment>();
        var story = new Scope(inTextBox: false, new FlowState(), cell: null, pending);
        TableState? table = null;

        using OpenXmlReader reader = OpenXmlReader.Create(part);
        while (reader.Read())
        {
            if (reader.IsEndElement)
            {
                // Rows are loaded whole, so the end of a streamed table is the only end that matters here.
                if (reader.ElementType == typeof(Table) && table is not null)
                {
                    table = null;
                    EndTable(story);
                }

                continue;
            }

            if (!reader.IsStartElement)
            {
                continue;
            }

            Type type = reader.ElementType;
            if (type == typeof(Paragraph))
            {
                ProcessParagraph((Paragraph)reader.LoadCurrentElement()!, story);
            }
            else if (type == typeof(Table))
            {
                table = BeginTable();
            }
            else if (type == typeof(TableRow))
            {
                table ??= BeginTable();
                ProcessRow((TableRow)reader.LoadCurrentElement()!, table, story);
            }
            else if (type == typeof(SectionProperties))
            {
                CollectSection((SectionProperties)reader.LoadCurrentElement()!);
            }
            else if (type == typeof(AlternateContentFallback))
            {
                reader.Skip();
            }

            // Anything else (the body, content controls, custom XML blocks, bookmarks...) is passed through: its
            // paragraphs and rows are met next, in document order.
            foreach (PendingSegment segment in pending)
            {
                yield return segment.Segment;
            }

            pending.Clear();
        }
    }

    /// <summary>Reads the segments of a story held in memory.</summary>
    /// <param name="root">The element whose children are the blocks of the story.</param>
    /// <param name="ct">Cancels the operation.</param>
    public List<TextSegment> ReadElement(OpenXmlElement root, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(root);
        Ct = ct;

        var pending = new List<PendingSegment>();
        WalkBlocks(root, new Scope(inTextBox: false, new FlowState(), cell: null, pending));
        var segments = new List<TextSegment>(pending.Count);
        foreach (PendingSegment segment in pending)
        {
            segments.Add(segment.Segment);
        }

        return segments;
    }

    /// <inheritdoc />
    protected override TableState CreateTable(int ordinal) => new(ordinal);

    /// <inheritdoc />
    // A table breaks the flow: the paragraph after it does not take the one before it as context.
    protected override void EndTable(Scope scope)
    {
        if (scope.Flow is { } flow)
        {
            flow.Previous = null;
        }
    }

    /// <inheritdoc />
    protected override void ProcessRow(TableRow row, TableState table, Scope outer)
    {
        Ct.ThrowIfCancellationRequested();

        int rowIndex = table.NextRow++;
        TableRowProperties? rowProperties = row.TableRowProperties;
        RowRole role = table.Header.BeginRow(rowIndex, rowProperties?.GetFirstChild<TableHeader>() is not null);
        int column = rowProperties?.GetFirstChild<GridBefore>()?.Val?.Value ?? 0;

        var cells = new List<TableCell>();
        CollectCells(row, cells);

        // The segments of the cells are held until the end of the row, so each one can carry the values of the row.
        var held = new List<PendingSegment>();
        List<RowCell>? rowCells = null;
        foreach (TableCell cell in cells)
        {
            TableCellProperties? properties = cell.TableCellProperties;
            int span = Math.Max(1, properties?.GridSpan?.Val?.Value ?? 1);
            VerticalMerge merge = GetVerticalMerge(properties);

            string? header = role == RowRole.Data ? table.Header.GetHeader(column) : null;
            var cellState = new CellState(new DocxTableCell(table.Ordinal, rowIndex, column), header, role == RowRole.Data);
            WalkBlocks(cell, new Scope(outer.InTextBox, flow: null, cellState, held));

            string cellText = string.Join('\n', cellState.Paragraphs);
            string? value = table.Header.ResolveMergedText(column, span, merge, cellText);
            if (role == RowRole.Header)
            {
                table.Header.SetHeader(column, span, merge == VerticalMerge.Continue ? value ?? string.Empty : string.Join(' ', cellState.Paragraphs));
            }
            else if (header is not null && !string.IsNullOrWhiteSpace(value))
            {
                (rowCells ??= []).Add(new RowCell(header, value));
            }

            column += span;
        }

        table.Header.EndRow();
        foreach (PendingSegment segment in held)
        {
            outer.Sink.Add(segment.WantsRow && rowCells is not null
                ? new PendingSegment(segment.Segment with { Row = rowCells }, WantsRow: false)
                : segment with { WantsRow = false });
        }
    }

    private static VerticalMerge GetVerticalMerge(TableCellProperties? properties)
    {
        if (properties?.VerticalMerge is not { } merge)
        {
            return VerticalMerge.None;
        }

        // A vMerge without a value continues the block above.
        return merge.Val?.Value == MergedCellValues.Restart ? VerticalMerge.Restart : VerticalMerge.Continue;
    }

    /// <inheritdoc />
    protected override void ProcessParagraph(Paragraph paragraph, Scope scope)
    {
        int number = NextParagraph(paragraph);
        List<PendingSegment> sink = scope.Sink;

        ParagraphText text = ParagraphText.Read(paragraph);
        CellState? cell = scope.Cell;
        string? context = cell is null ? scope.Flow!.Previous : cell.HeaderContext;

        if (!string.IsNullOrWhiteSpace(text.Text))
        {
            sink.Add(new PendingSegment(
                new TextSegment(CreateLocation(number, DocxContent.Paragraph, 0, scope), text.Text, context),
                WantsRow: cell is { IsData: true }));
        }

        cell?.Paragraphs.Add(text.Text);

        if (!string.IsNullOrWhiteSpace(text.DeletedText))
        {
            AddSegment(sink, scope, number, DocxContent.DeletedText, 0, text.DeletedText, context);
        }

        foreach (ParagraphField field in text.Fields)
        {
            if (!string.IsNullOrWhiteSpace(field.Code))
            {
                AddSegment(sink, scope, number, DocxContent.FieldCode, field.Ordinal, field.Code, context);
            }
        }

        foreach (ParagraphHyperlink link in text.Hyperlinks)
        {
            if (link.RelationshipId is { } relationshipId
                && _externalTargets.TryGetValue(relationshipId, out string? target)
                && !string.IsNullOrWhiteSpace(target))
            {
                AddSegment(sink, scope, number, DocxContent.HyperlinkTarget, link.Ordinal, target, context);
            }

            if (!string.IsNullOrWhiteSpace(link.Tooltip))
            {
                AddSegment(sink, scope, number, DocxContent.HyperlinkTooltip, link.Ordinal, link.Tooltip, context);
            }
        }

        foreach (ParagraphDrawing drawing in text.Drawings)
        {
            int ordinal = NextDrawing();
            if (!string.IsNullOrWhiteSpace(drawing.Description))
            {
                AddSegment(sink, scope, number, DocxContent.AltDescription, ordinal, drawing.Description, context);
            }

            if (!string.IsNullOrWhiteSpace(drawing.Title))
            {
                AddSegment(sink, scope, number, DocxContent.AltTitle, ordinal, drawing.Title, context);
            }
        }

        if (scope.Flow is { } flow)
        {
            flow.Previous = ToContext(text.Text);
        }

        // A text box is a flow of its own; its paragraphs are numbered after the paragraph that holds it.
        foreach (OpenXmlElement textBox in text.TextBoxes)
        {
            WalkBlocks(textBox, new Scope(inTextBox: true, new FlowState(), cell: null, sink));
        }
    }

    private void AddSegment(List<PendingSegment> sink, Scope scope, int number, DocxContent content, int index, string text, string? context) =>
        sink.Add(new PendingSegment(new TextSegment(CreateLocation(number, content, index, scope), text, context), WantsRow: false));

    private DocxLocation CreateLocation(int number, DocxContent content, int index, Scope scope) =>
        new(_documentId, _part, _partIndex, number, content, index, scope.Cell?.Location, scope.InTextBox);

    // The text of a short paragraph, trimmed; a long or empty one gives no context.
    private static string? ToContext(string text)
    {
        ReadOnlySpan<char> trimmed = text.AsSpan().Trim();
        return trimmed.Length is > 0 and <= MaxContextLength ? trimmed.ToString() : null;
    }

    // A held segment: only the paragraphs of the cells of a row below the header take the values of the row.
    internal readonly record struct PendingSegment(TextSegment Segment, bool WantsRow);

    // The previous paragraph of a flow (the story or a text box), kept to give the next paragraph its context.
    internal sealed class FlowState
    {
        public string? Previous { get; set; }
    }

    internal sealed class CellState(DocxTableCell location, string? headerContext, bool isData)
    {
        public DocxTableCell Location { get; } = location;

        public string? HeaderContext { get; } = headerContext;

        public bool IsData { get; } = isData;

        public List<string> Paragraphs { get; } = [];
    }

    /// <summary>Where a paragraph sits: a flow (story or text box) or a table cell, whether a text box encloses it, and where its segments go.</summary>
    internal sealed class Scope
    {
        internal Scope(bool inTextBox, FlowState? flow, CellState? cell, List<PendingSegment> sink)
        {
            InTextBox = inTextBox;
            Flow = flow;
            Cell = cell;
            Sink = sink;
        }

        public bool InTextBox { get; }

        internal FlowState? Flow { get; }

        internal CellState? Cell { get; }

        internal List<PendingSegment> Sink { get; }
    }

    /// <summary>The rows of one table while they are read.</summary>
    internal sealed class TableState(int ordinal)
    {
        public int Ordinal { get; } = ordinal;

        public int NextRow { get; set; }

        public TableHeaderTracker Header { get; } = new();
    }
}
