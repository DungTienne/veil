using System.Xml;
using DocumentFormat.OpenXml.Packaging;
using Veil.Core.Documents.Xlsx;
using Veil.Core.Model;

namespace Veil.Core.Documents.Docx;

/// <summary>
/// Reads the text of the parts a Word document links to that are not stories: charts, SmartArt graphics and custom XML.
/// The parts are small compared to the body, so each is streamed once and nothing is kept.
/// </summary>
internal static class EmbeddedPartReader
{
    /// <summary>
    /// Streams the paragraphs of the charts hanging off the given parts (a chart then its user shapes, each chart once).
    /// </summary>
    /// <param name="documentId">Id used in the locations.</param>
    /// <param name="containers">The parts that can hold charts: the main document, headers, footers, notes, comments, glossary.</param>
    /// <param name="ct">Cancels the operation.</param>
    public static IEnumerable<TextSegment> ReadCharts(string documentId, IReadOnlyList<OpenXmlPartContainer> containers, CancellationToken ct)
    {
        var seen = new HashSet<Uri>();
        int chartIndex = 0;
        foreach (OpenXmlPartContainer container in containers)
        {
            foreach (ChartPart chart in container.GetPartsOfType<ChartPart>())
            {
                if (!seen.Add(chart.Uri))
                {
                    continue;
                }

                int paragraph = 0;
                foreach (OpenXmlPart textPart in PartTextReader.EnumerateChartTextParts(chart))
                {
                    foreach (string text in PartTextReader.ReadParagraphs(textPart, ct))
                    {
                        if (!string.IsNullOrWhiteSpace(text))
                        {
                            yield return new TextSegment(new DocxLocation(documentId, DocxPart.Chart, chartIndex, paragraph), text);
                        }

                        paragraph++;
                    }
                }

                chartIndex++;
            }
        }
    }

    /// <summary>Streams the paragraphs of the SmartArt data parts hanging off the given parts (each part once).</summary>
    /// <param name="documentId">Id used in the locations.</param>
    /// <param name="containers">The parts that can hold SmartArt graphics.</param>
    /// <param name="ct">Cancels the operation.</param>
    public static IEnumerable<TextSegment> ReadSmartArt(string documentId, IReadOnlyList<OpenXmlPartContainer> containers, CancellationToken ct)
    {
        var seen = new HashSet<Uri>();
        int partIndex = 0;
        foreach (OpenXmlPartContainer container in containers)
        {
            foreach (DiagramDataPart data in container.GetPartsOfType<DiagramDataPart>())
            {
                if (!seen.Add(data.Uri))
                {
                    continue;
                }

                int paragraph = 0;
                foreach (string text in PartTextReader.ReadParagraphs(data, ct))
                {
                    if (!string.IsNullOrWhiteSpace(text))
                    {
                        yield return new TextSegment(new DocxLocation(documentId, DocxPart.SmartArt, partIndex, paragraph), text);
                    }

                    paragraph++;
                }

                partIndex++;
            }
        }
    }

    /// <summary>Streams the text nodes of the custom XML parts of the document; nodes that are only whitespace are skipped.</summary>
    /// <param name="documentId">Id used in the locations.</param>
    /// <param name="main">The main document part.</param>
    /// <param name="ct">Cancels the operation.</param>
    public static IEnumerable<TextSegment> ReadCustomXml(string documentId, MainDocumentPart main, CancellationToken ct)
    {
        int partIndex = 0;
        foreach (CustomXmlPart customPart in main.CustomXmlParts)
        {
            using Stream stream = customPart.GetStream(FileMode.Open, FileAccess.Read);

            // A DOCTYPE is ignored, never resolved: the package may not reach out to anything.
            var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Ignore, XmlResolver = null };
            using var reader = XmlReader.Create(stream, settings);
            int node = 0;
            while (reader.Read())
            {
                if (reader.NodeType is not (XmlNodeType.Text or XmlNodeType.CDATA))
                {
                    continue;
                }

                ct.ThrowIfCancellationRequested();
                string value = reader.Value;
                if (!string.IsNullOrWhiteSpace(value))
                {
                    yield return new TextSegment(new DocxLocation(documentId, DocxPart.CustomXml, partIndex, node), value);
                    node++;
                }
            }

            partIndex++;
        }
    }
}
