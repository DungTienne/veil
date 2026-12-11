using System.Text;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Office2019.Excel.ThreadedComments;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Spreadsheet;
using Veil.Core.Model;
using A = DocumentFormat.OpenXml.Drawing;
using Xdr = DocumentFormat.OpenXml.Drawing.Spreadsheet;

namespace Veil.Core.Documents.Xlsx;

/// <summary>
/// Reads the text held in the parts that hang off a sheet: notes, threaded comments, and the paragraphs of drawings
/// and charts. These parts are small compared to the sheet data, so each one is streamed once and nothing is kept.
/// </summary>
internal sealed class PartTextReader
{
    private readonly string _documentId;
    private readonly XlsxSheetInfo _sheet;

    /// <summary>Creates a reader for the parts of one sheet.</summary>
    /// <param name="documentId">Id used in the locations.</param>
    /// <param name="sheet">The sheet the parts belong to.</param>
    public PartTextReader(string documentId, XlsxSheetInfo sheet)
    {
        _documentId = documentId;
        _sheet = sheet;
    }

    /// <summary>Streams notes, threaded comments, drawing text and chart text of a worksheet.</summary>
    /// <param name="part">The worksheet part.</param>
    /// <param name="ct">Cancels the operation.</param>
    public IEnumerable<TextSegment> ReadWorksheetParts(WorksheetPart part, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(part);

        if (part.WorksheetCommentsPart is { } notes)
        {
            foreach (TextSegment segment in ReadNotes(notes, ct))
            {
                yield return segment;
            }
        }

        foreach (WorksheetThreadedCommentsPart comments in part.WorksheetThreadedCommentsParts)
        {
            foreach (TextSegment segment in ReadThreadedComments(comments, ct))
            {
                yield return segment;
            }
        }

        foreach (TextSegment segment in ReadDrawings(part.DrawingsPart, ct))
        {
            yield return segment;
        }
    }

    /// <summary>Streams the paragraphs of a drawing part and then of the charts it holds (both are optional).</summary>
    /// <param name="drawingsPart">The drawing part of the sheet, or null.</param>
    /// <param name="ct">Cancels the operation.</param>
    public IEnumerable<TextSegment> ReadDrawings(DrawingsPart? drawingsPart, CancellationToken ct)
    {
        if (drawingsPart is null)
        {
            yield break;
        }

        int drawingIndex = 0;
        foreach (string paragraph in ReadParagraphs(drawingsPart, ct))
        {
            if (!string.IsNullOrWhiteSpace(paragraph))
            {
                yield return Segment(XlsxPart.Drawing, null, drawingIndex, paragraph);
            }

            drawingIndex++;
        }

        foreach (TextSegment segment in ReadAltText(drawingsPart, ct))
        {
            yield return segment;
        }

        int smartArtIndex = 0;
        foreach (DiagramDataPart dataPart in drawingsPart.DiagramDataParts)
        {
            foreach (string paragraph in ReadParagraphs(dataPart, ct))
            {
                if (!string.IsNullOrWhiteSpace(paragraph))
                {
                    yield return Segment(XlsxPart.SmartArt, null, smartArtIndex, paragraph);
                }

                smartArtIndex++;
            }
        }

        int chartIndex = 0;
        foreach (ChartPart chartPart in drawingsPart.ChartParts)
        {
            foreach (OpenXmlPart textPart in EnumerateChartTextParts(chartPart))
            {
                foreach (string paragraph in ReadParagraphs(textPart, ct))
                {
                    if (!string.IsNullOrWhiteSpace(paragraph))
                    {
                        yield return Segment(XlsxPart.Chart, null, chartIndex, paragraph);
                    }

                    chartIndex++;
                }
            }
        }
    }

    /// <summary>Streams the description and the title of every object of a drawing (picture, shape, chart frame, group).</summary>
    /// <param name="drawingsPart">The drawing part.</param>
    /// <param name="ct">Cancels the operation.</param>
    private IEnumerable<TextSegment> ReadAltText(DrawingsPart drawingsPart, CancellationToken ct)
    {
        using OpenXmlReader reader = OpenXmlReader.Create(drawingsPart);
        int ordinal = 0;
        while (reader.Read())
        {
            if (!reader.IsStartElement)
            {
                continue;
            }

            Type elementType = reader.ElementType;
            if (elementType == typeof(AlternateContentFallback))
            {
                reader.Skip();
                continue;
            }

            if (elementType != typeof(Xdr.NonVisualDrawingProperties))
            {
                continue;
            }

            ct.ThrowIfCancellationRequested();
            if (reader.HasAttributes)
            {
                foreach (OpenXmlAttribute attribute in reader.Attributes)
                {
                    int kind = attribute.LocalName switch
                    {
                        "descr" => 0,
                        "title" => 1,
                        _ => -1,
                    };

                    if (kind >= 0 && !string.IsNullOrWhiteSpace(attribute.Value))
                    {
                        yield return Segment(XlsxPart.AltText, null, (ordinal * 2) + kind, attribute.Value);
                    }
                }
            }

            ordinal++;
        }
    }

    /// <summary>The parts of a chart that can hold paragraphs: the chart itself, then the text boxes drawn inside it.</summary>
    /// <param name="chartPart">The chart part.</param>
    internal static IEnumerable<OpenXmlPart> EnumerateChartTextParts(ChartPart chartPart)
    {
        yield return chartPart;
        if (chartPart.ChartDrawingPart is { } userShapes)
        {
            yield return userShapes;
        }
    }

    /// <summary>
    /// Streams the text of every DrawingML paragraph (<c>a:p</c>) of a part in document order, empty paragraphs included
    /// so that the ordinal of a paragraph is stable. The <c>Fallback</c> branch of markup compatibility blocks is skipped:
    /// it repeats the text of the <c>Choice</c> branch.
    /// </summary>
    /// <param name="part">A drawing, chart or chart drawing part.</param>
    /// <param name="ct">Cancels the operation.</param>
    internal static IEnumerable<string> ReadParagraphs(OpenXmlPart part, CancellationToken ct)
    {
        using OpenXmlReader reader = OpenXmlReader.Create(part);
        while (reader.Read())
        {
            if (!reader.IsStartElement)
            {
                continue;
            }

            Type elementType = reader.ElementType;
            if (elementType == typeof(AlternateContentFallback))
            {
                reader.Skip();
            }
            else if (elementType == typeof(A.Paragraph))
            {
                ct.ThrowIfCancellationRequested();
                yield return GetParagraphText((A.Paragraph)reader.LoadCurrentElement()!);
            }
        }
    }

    /// <summary>The visible text of a paragraph: its runs and fields joined; line breaks add no character.</summary>
    /// <param name="paragraph">The <c>a:p</c> element.</param>
    internal static string GetParagraphText(A.Paragraph paragraph)
    {
        string? first = null;
        StringBuilder? builder = null;
        for (OpenXmlElement? child = paragraph.FirstChild; child is not null; child = child.NextSibling())
        {
            string? piece = child switch
            {
                A.Run run => run.Text?.Text,
                A.Field field => field.Text?.Text,
                _ => null,
            };

            if (string.IsNullOrEmpty(piece))
            {
                continue;
            }

            if (first is null)
            {
                first = piece;
            }
            else
            {
                builder ??= new StringBuilder(first);
                builder.Append(piece);
            }
        }

        return builder?.ToString() ?? first ?? string.Empty;
    }

    private IEnumerable<TextSegment> ReadNotes(WorksheetCommentsPart notesPart, CancellationToken ct)
    {
        using OpenXmlReader reader = OpenXmlReader.Create(notesPart);
        while (reader.Read())
        {
            if (!reader.IsStartElement || reader.ElementType != typeof(Comment))
            {
                continue;
            }

            ct.ThrowIfCancellationRequested();
            var note = (Comment)reader.LoadCurrentElement()!;
            if (note.CommentText is { } commentText)
            {
                string text = RichText.Read(commentText, out _);
                if (!string.IsNullOrWhiteSpace(text))
                {
                    yield return Segment(XlsxPart.Note, note.Reference?.Value, 0, text);
                }
            }
        }
    }

    private IEnumerable<TextSegment> ReadThreadedComments(WorksheetThreadedCommentsPart commentsPart, CancellationToken ct)
    {
        using OpenXmlReader reader = OpenXmlReader.Create(commentsPart);
        int ordinal = 0;
        while (reader.Read())
        {
            if (!reader.IsStartElement || reader.ElementType != typeof(ThreadedComment))
            {
                continue;
            }

            ct.ThrowIfCancellationRequested();
            var comment = (ThreadedComment)reader.LoadCurrentElement()!;
            string? text = comment.ThreadedCommentText?.Text;
            if (!string.IsNullOrWhiteSpace(text))
            {
                yield return Segment(XlsxPart.ThreadedComment, comment.Ref?.Value, ordinal, text);
            }

            ordinal++;
        }
    }

    private TextSegment Segment(XlsxPart part, string? cellReference, int index, string text) =>
        new(new XlsxLocation(_documentId, _sheet.Index, _sheet.Name, part, cellReference, index), text);
}
