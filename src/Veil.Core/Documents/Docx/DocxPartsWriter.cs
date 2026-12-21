using System.Xml;
using System.Xml.Linq;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using Veil.Core.Documents.Xlsx;
using Veil.Core.Model;
using A = DocumentFormat.OpenXml.Drawing;

namespace Veil.Core.Documents.Docx;

/// <summary>
/// Applies the edits to the parts a Word document links to that are not stories (charts, SmartArt graphics, custom XML)
/// in the output package, and cleans what those parts store as a copy of data: the value caches of charts, the workbook
/// embedded in a chart, and the drawing a SmartArt keeps for older readers. The parts are numbered exactly as
/// <see cref="EmbeddedPartReader"/> numbers them.
/// </summary>
internal static class DocxPartsWriter
{
    /// <summary>Writes the charts, SmartArt graphics and custom XML parts.</summary>
    /// <param name="index">The approved edits.</param>
    /// <param name="main">The main document part of the output package.</param>
    /// <param name="containers">The parts that can hold charts and SmartArt, in the order of <see cref="DocxTextReader"/>.</param>
    /// <param name="stats">Collects what the report needs.</param>
    /// <param name="restoreMode">True for a restore: the caches and the embedded workbooks of charts stay.</param>
    /// <param name="ct">Cancels the operation.</param>
    public static void Write(
        DocxEditIndex index, MainDocumentPart main, IReadOnlyList<OpenXmlPartContainer> containers, DocxApplyStats stats, bool restoreMode, CancellationToken ct)
    {
        WriteCharts(index, containers, stats, restoreMode, ct);
        WriteSmartArt(index, containers, ct);
        WriteCustomXml(index, main, ct);
    }

    private static void WriteCharts(DocxEditIndex index, IReadOnlyList<OpenXmlPartContainer> containers, DocxApplyStats stats, bool restoreMode, CancellationToken ct)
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

                ct.ThrowIfCancellationRequested();
                stats.HasCharts = true;
                StoryEdits? edits = index.For(DocxPart.Chart, chartIndex++);
                int ordinal = 0;
                foreach (OpenXmlPart textPart in PartTextReader.EnumerateChartTextParts(chart))
                {
                    if (EditParagraphs(textPart.RootElement, edits, ref ordinal, mirror: null))
                    {
                        textPart.RootElement!.Save();
                    }
                }

                if (!restoreMode)
                {
                    stats.RemovedChartWorkbooks += PartTextWriter.CleanChart(chart);
                }
            }
        }
    }

    private static void WriteSmartArt(DocxEditIndex index, IReadOnlyList<OpenXmlPartContainer> containers, CancellationToken ct)
    {
        var seen = new HashSet<Uri>();
        int partIndex = 0;
        Dictionary<string, string>? mirror = null;
        foreach (OpenXmlPartContainer container in containers)
        {
            foreach (DiagramDataPart data in container.GetPartsOfType<DiagramDataPart>())
            {
                if (!seen.Add(data.Uri))
                {
                    continue;
                }

                ct.ThrowIfCancellationRequested();
                StoryEdits? edits = index.For(DocxPart.SmartArt, partIndex++);
                int ordinal = 0;
                if (EditParagraphs(data.RootElement, edits, ref ordinal, mirror ??= []))
                {
                    data.RootElement!.Save();
                }
            }
        }

        if (mirror is null || mirror.Count == 0)
        {
            return;
        }

        // The drawing that a SmartArt keeps for older readers renders the same text again.
        seen.Clear();
        foreach (OpenXmlPartContainer container in containers)
        {
            foreach (DiagramPersistLayoutPart layoutPart in container.GetPartsOfType<DiagramPersistLayoutPart>())
            {
                if (!seen.Add(layoutPart.Uri) || layoutPart.RootElement is not { } layoutRoot)
                {
                    continue;
                }

                var copies = new List<A.Paragraph>();
                PartTextWriter.Collect(layoutRoot, copies, [], inFallback: false);
                if (PartTextWriter.MirrorParagraphs(copies, mirror))
                {
                    layoutRoot.Save();
                }
            }
        }
    }

    // Applies the edits of a part to its DrawingML paragraphs, counted like PartTextReader.ReadParagraphs (empty ones too,
    // the Fallback branch of a compatibility block not). An edit is mirrored into the Fallback copies and into the mirror
    // dictionary (old paragraph text to new), so no copy of the old text stays.
    private static bool EditParagraphs(OpenXmlElement? root, StoryEdits? edits, ref int ordinal, Dictionary<string, string>? mirror)
    {
        if (root is null)
        {
            return false;
        }

        var content = new List<A.Paragraph>();
        var fallback = new List<A.Paragraph>();
        PartTextWriter.Collect(root, content, fallback, inFallback: false);

        Dictionary<string, string>? local = mirror;
        bool changed = false;
        foreach (A.Paragraph paragraph in content)
        {
            string text = PartTextReader.GetParagraphText(paragraph);
            if (edits is not null && !string.IsNullOrWhiteSpace(text) && edits.TryGet(ordinal, DocxContent.Paragraph, 0, out EditGroup? group))
            {
                ResolvedEdit[] resolved = group.Resolve(text.Length);
                group.Consumed = true;
                (local ??= [])[text] = TextEdits.Apply(text, resolved);
                StringItemEditor.Apply(paragraph, resolved);
                changed = true;
            }

            ordinal++;
        }

        return PartTextWriter.MirrorParagraphs(fallback, local) || changed;
    }

    private static void WriteCustomXml(DocxEditIndex index, MainDocumentPart main, CancellationToken ct)
    {
        int partIndex = 0;
        foreach (CustomXmlPart customPart in main.CustomXmlParts)
        {
            ct.ThrowIfCancellationRequested();
            StoryEdits? edits = index.For(DocxPart.CustomXml, partIndex++);
            if (edits is null)
            {
                continue;
            }

            XDocument document;
            using (Stream input = customPart.GetStream(FileMode.Open, FileAccess.Read))
            {
                // A DOCTYPE is ignored, never resolved: the package may not reach out to anything.
                var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Ignore, XmlResolver = null };
                using var reader = XmlReader.Create(input, settings);
                document = XDocument.Load(reader, LoadOptions.PreserveWhitespace);
            }

            // Counted like EmbeddedPartReader.ReadCustomXml: the text nodes that are not blank.
            int node = 0;
            bool changed = false;
            foreach (XText text in document.DescendantNodes().OfType<XText>())
            {
                if (string.IsNullOrWhiteSpace(text.Value))
                {
                    continue;
                }

                if (edits.TryGet(node, DocxContent.Paragraph, 0, out EditGroup? group))
                {
                    ResolvedEdit[] resolved = group.Resolve(text.Value.Length);
                    group.Consumed = true;
                    text.Value = TextEdits.Apply(text.Value, resolved);
                    changed = true;
                }

                node++;
            }

            if (changed)
            {
                using Stream output = customPart.GetStream(FileMode.Create, FileAccess.Write);
                document.Save(output, SaveOptions.DisableFormatting);
            }
        }
    }
}
