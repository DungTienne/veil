using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Office2019.Excel.ThreadedComments;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Spreadsheet;
using Veil.Core.Model;
using A = DocumentFormat.OpenXml.Drawing;
using C = DocumentFormat.OpenXml.Drawing.Charts;
using Xdr = DocumentFormat.OpenXml.Drawing.Spreadsheet;

namespace Veil.Core.Documents.Xlsx;

/// <summary>
/// Applies the edits to the parts that hang off a sheet (notes, threaded comments, drawings, charts, SmartArt) in the output
/// package, and cleans what those parts store as a copy of data: the value caches of charts and the embedded workbook of
/// a chart. These parts are small, so each is edited as a tree and saved.
/// </summary>
internal sealed class PartTextWriter
{
    private static readonly HashSet<string> _chartCacheNames = new(StringComparer.Ordinal)
    {
        "strCache", "numCache", "multiLvlStrCache", "dlblRangeCache",
    };

    private readonly SheetEdits? _edits;
    private readonly XlsxApplyStats _stats;
    private readonly bool _keepCaches;

    /// <summary>Creates the writer of the parts of one sheet.</summary>
    /// <param name="edits">The edits of the sheet, or null when it has none.</param>
    /// <param name="stats">Collects what the report needs.</param>
    /// <param name="keepCaches">True for a restore: the value caches and the embedded workbook of a chart stay as they are.</param>
    public PartTextWriter(SheetEdits? edits, XlsxApplyStats stats, bool keepCaches = false)
    {
        _edits = edits;
        _stats = stats;
        _keepCaches = keepCaches;
    }

    /// <summary>Edits the notes, threaded comments and drawings of a worksheet.</summary>
    /// <param name="part">The worksheet part of the output package.</param>
    /// <param name="ct">Cancels the operation.</param>
    public void WriteWorksheetParts(WorksheetPart part, CancellationToken ct)
    {
        if (part.WorksheetCommentsPart is { } notes)
        {
            WriteNotes(notes);
        }

        foreach (WorksheetThreadedCommentsPart comments in part.WorksheetThreadedCommentsParts)
        {
            WriteThreadedComments(comments);
        }

        WriteDrawings(part.DrawingsPart, ct);
    }

    /// <summary>Edits and cleans a drawing part and what it holds: text boxes, alt text, SmartArt and charts.</summary>
    /// <param name="drawingsPart">The drawing part, or null.</param>
    /// <param name="ct">Cancels the operation.</param>
    public void WriteDrawings(DrawingsPart? drawingsPart, CancellationToken ct)
    {
        if (drawingsPart is null)
        {
            return;
        }

        ct.ThrowIfCancellationRequested();
        int ordinal = 0;
        if (EditParagraphs(drawingsPart.RootElement, XlsxPart.Drawing, ref ordinal))
        {
            drawingsPart.RootElement!.Save();
        }

        if (EditAltText(drawingsPart.RootElement))
        {
            drawingsPart.RootElement!.Save();
        }

        WriteSmartArt(drawingsPart);

        int chartOrdinal = 0;
        foreach (ChartPart chartPart in drawingsPart.ChartParts)
        {
            _stats.HasCharts = true;
            foreach (OpenXmlPart textPart in PartTextReader.EnumerateChartTextParts(chartPart))
            {
                if (EditParagraphs(textPart.RootElement, XlsxPart.Chart, ref chartOrdinal))
                {
                    textPart.RootElement!.Save();
                }
            }

            if (!_keepCaches)
            {
                _stats.RemovedChartWorkbooks += CleanChart(chartPart);
            }
        }
    }

    // Walks the tree in document order and splits the matches into those in normal content and those in the Fallback
    // branch of a markup compatibility block (a copy of the Choice branch that the reader skips).
    internal static void Collect<T>(OpenXmlElement parent, List<T> content, List<T> fallback, bool inFallback)
        where T : OpenXmlElement
    {
        for (OpenXmlElement? child = parent.FirstChild; child is not null; child = child.NextSibling())
        {
            if (child is T match)
            {
                (inFallback ? fallback : content).Add(match);
            }
            else
            {
                Collect(child, content, fallback, inFallback || child is AlternateContentFallback);
            }
        }
    }

    private void WriteNotes(WorksheetCommentsPart part)
    {
        if (_edits is null || part.Comments is not { } comments)
        {
            return;
        }

        bool changed = false;
        foreach (Comment note in comments.Descendants<Comment>())
        {
            if (note.CommentText is not { } commentText)
            {
                continue;
            }

            string text = RichText.Read(commentText, out _);
            if (!string.IsNullOrWhiteSpace(text) && _edits.TryGet(XlsxPart.Note, note.Reference?.Value, 0, out EditGroup? group))
            {
                ResolvedEdit[] resolved = group.Resolve(text.Length);
                group.Consumed = true;
                StringItemEditor.Apply(commentText, resolved);
                changed = true;
            }
        }

        if (changed)
        {
            comments.Save();
        }
    }

    private void WriteThreadedComments(WorksheetThreadedCommentsPart part)
    {
        if (_edits is null || part.ThreadedComments is not { } root)
        {
            return;
        }

        bool changed = false;
        int ordinal = 0;
        foreach (ThreadedComment comment in root.Elements<ThreadedComment>())
        {
            string? text = comment.ThreadedCommentText?.Text;
            if (!string.IsNullOrWhiteSpace(text) && _edits.TryGet(XlsxPart.ThreadedComment, comment.Ref?.Value, ordinal, out EditGroup? group))
            {
                ResolvedEdit[] resolved = group.Resolve(text.Length);
                group.Consumed = true;
                comment.ThreadedCommentText!.Text = TextEdits.Apply(text, resolved);
                changed = true;
            }

            ordinal++;
        }

        if (changed)
        {
            root.Save();
        }
    }

    private bool EditParagraphs(OpenXmlElement? root, XlsxPart partKind, ref int ordinal)
    {
        if (root is null)
        {
            return false;
        }

        var content = new List<A.Paragraph>();
        var fallback = new List<A.Paragraph>();
        Collect(root, content, fallback, inFallback: false);

        Dictionary<string, string>? mirror = null;
        bool changed = false;
        foreach (A.Paragraph paragraph in content)
        {
            string text = PartTextReader.GetParagraphText(paragraph);
            if (_edits is not null && !string.IsNullOrWhiteSpace(text) && _edits.TryGet(partKind, null, ordinal, out EditGroup? group))
            {
                ResolvedEdit[] resolved = group.Resolve(text.Length);
                group.Consumed = true;
                (mirror ??= [])[text] = TextEdits.Apply(text, resolved);
                StringItemEditor.Apply(paragraph, resolved);
                changed = true;
            }

            ordinal++;
        }

        return MirrorParagraphs(fallback, mirror) || changed;
    }

    // A fallback paragraph with the old text of an edited paragraph gets the new text, so the old text is not left in the part.
    internal static bool MirrorParagraphs(List<A.Paragraph> copies, Dictionary<string, string>? mirror)
    {
        if (mirror is null)
        {
            return false;
        }

        bool changed = false;
        foreach (A.Paragraph copy in copies)
        {
            if (mirror.TryGetValue(PartTextReader.GetParagraphText(copy), out string? replacement))
            {
                StringItemEditor.Replace(copy, replacement);
                changed = true;
            }
        }

        return changed;
    }

    private bool EditAltText(OpenXmlElement? root)
    {
        if (_edits is null || root is null)
        {
            return false;
        }

        var content = new List<Xdr.NonVisualDrawingProperties>();
        var fallback = new List<Xdr.NonVisualDrawingProperties>();
        Collect(root, content, fallback, inFallback: false);

        Dictionary<string, string>? mirror = null;
        bool changed = false;
        for (int ordinal = 0; ordinal < content.Count; ordinal++)
        {
            Xdr.NonVisualDrawingProperties properties = content[ordinal];
            string? description = properties.Description?.Value;
            if (!string.IsNullOrWhiteSpace(description) && _edits.TryGet(XlsxPart.AltText, null, ordinal * 2, out EditGroup? descriptionGroup))
            {
                string newText = TextEdits.Apply(description, ResolveAndConsume(descriptionGroup, description.Length));
                properties.Description = newText;
                (mirror ??= [])[description] = newText;
                changed = true;
            }

            string? title = properties.Title?.Value;
            if (!string.IsNullOrWhiteSpace(title) && _edits.TryGet(XlsxPart.AltText, null, (ordinal * 2) + 1, out EditGroup? titleGroup))
            {
                string newText = TextEdits.Apply(title, ResolveAndConsume(titleGroup, title.Length));
                properties.Title = newText;
                (mirror ??= [])[title] = newText;
                changed = true;
            }
        }

        if (mirror is not null)
        {
            foreach (Xdr.NonVisualDrawingProperties copy in fallback)
            {
                if (copy.Description?.Value is { } copyDescription && mirror.TryGetValue(copyDescription, out string? newDescription))
                {
                    copy.Description = newDescription;
                }

                if (copy.Title?.Value is { } copyTitle && mirror.TryGetValue(copyTitle, out string? newTitle))
                {
                    copy.Title = newTitle;
                }
            }
        }

        return changed;
    }

    private static ResolvedEdit[] ResolveAndConsume(EditGroup group, int textLength)
    {
        ResolvedEdit[] resolved = group.Resolve(textLength);
        group.Consumed = true;
        return resolved;
    }

    private void WriteSmartArt(DrawingsPart drawingsPart)
    {
        int ordinal = 0;
        Dictionary<string, string>? mirror = null;
        foreach (DiagramDataPart dataPart in drawingsPart.DiagramDataParts)
        {
            if (dataPart.RootElement is not { } root)
            {
                continue;
            }

            var paragraphs = new List<A.Paragraph>();
            Collect(root, paragraphs, [], inFallback: false);
            bool changed = false;
            foreach (A.Paragraph paragraph in paragraphs)
            {
                string text = PartTextReader.GetParagraphText(paragraph);
                if (_edits is not null && !string.IsNullOrWhiteSpace(text) && _edits.TryGet(XlsxPart.SmartArt, null, ordinal, out EditGroup? group))
                {
                    ResolvedEdit[] resolved = ResolveAndConsume(group, text.Length);
                    (mirror ??= [])[text] = TextEdits.Apply(text, resolved);
                    StringItemEditor.Apply(paragraph, resolved);
                    changed = true;
                }

                ordinal++;
            }

            if (changed)
            {
                root.Save();
            }
        }

        if (mirror is null)
        {
            return;
        }

        // The drawing part that a SmartArt keeps for older readers renders the same text again.
        foreach (DiagramPersistLayoutPart layoutPart in drawingsPart.DiagramPersistLayoutParts)
        {
            if (layoutPart.RootElement is not { } layoutRoot)
            {
                continue;
            }

            var copies = new List<A.Paragraph>();
            Collect(layoutRoot, copies, [], inFallback: false);
            if (MirrorParagraphs(copies, mirror))
            {
                layoutRoot.Save();
            }
        }
    }

    /// <summary>Drops the value caches of a chart and the workbook embedded in it (both copy the data the chart is drawn from).</summary>
    /// <param name="chartPart">The chart part of the output package.</param>
    /// <returns>The number of embedded workbooks removed.</returns>
    internal static int CleanChart(ChartPart chartPart)
    {
        if (chartPart.RootElement is not { } root)
        {
            return 0;
        }

        bool changed = false;
        int removedWorkbooks = 0;

        // The caches hold a copy of the cell values the chart is drawn from; Excel rebuilds them from the formulas.
        var caches = root.Descendants().Where(static element => _chartCacheNames.Contains(element.LocalName)).ToList();
        foreach (OpenXmlElement cache in caches)
        {
            cache.Remove();
            changed = true;
        }

        // The chart's own copy of the data (an embedded workbook) holds the same values again.
        foreach (C.ExternalData externalData in root.Descendants<C.ExternalData>().ToList())
        {
            string? id = externalData.Id?.Value;
            if (id is not null)
            {
                if (chartPart.TryGetPartById(id, out OpenXmlPart? embedded))
                {
                    chartPart.DeletePart(embedded);
                    removedWorkbooks++;
                }
                else if (chartPart.ExternalRelationships.Any(relationship => relationship.Id == id))
                {
                    chartPart.DeleteExternalRelationship(id);
                }
            }

            externalData.Remove();
            changed = true;
        }

        if (changed)
        {
            root.Save();
        }

        return removedWorkbooks;
    }
}
