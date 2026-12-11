using System.Globalization;
using System.Security;
using System.Text;
using System.Text.RegularExpressions;
using DocumentFormat.OpenXml.Packaging;

namespace Veil.Core.Tests.Documents.Docx;

/// <summary>
/// Generates small .docx files full of fake data for tests, so no binary file is committed. The XML of every part is
/// written by hand so the tests control exactly what is stored (split runs, tracked changes, fields, text boxes, ...).
/// The body is a list of block elements; headers, notes, comments, charts and the like are added as parts.
/// </summary>
/// <remarks>
/// The text <c>{{LINK:target}}</c> in the XML of any part is replaced by the id of an external hyperlink relationship to
/// that target, created on that part. <c>{{SECT:n}}</c> is replaced by the section properties of section n.
/// </remarks>
internal sealed partial class DocxTestFileBuilder
{
    /// <summary>The namespace declarations every generated part carries.</summary>
    public const string Namespaces =
        "xmlns:w=\"http://schemas.openxmlformats.org/wordprocessingml/2006/main\" "
        + "xmlns:r=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships\" "
        + "xmlns:mc=\"http://schemas.openxmlformats.org/markup-compatibility/2006\" "
        + "xmlns:wp=\"http://schemas.openxmlformats.org/drawingml/2006/wordprocessingDrawing\" "
        + "xmlns:a=\"http://schemas.openxmlformats.org/drawingml/2006/main\" "
        + "xmlns:pic=\"http://schemas.openxmlformats.org/drawingml/2006/picture\" "
        + "xmlns:wps=\"http://schemas.microsoft.com/office/word/2010/wordprocessingShape\" "
        + "xmlns:v=\"urn:schemas-microsoft-com:vml\" "
        + "xmlns:o=\"urn:schemas-microsoft-com:office:office\"";

    private const string XmlHeader = "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>";
    private const string RelationshipsNamespace = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";

    private readonly List<string> _blocks = [];
    private readonly List<HeaderFooterSpec> _headerFooters = [];
    private readonly List<HeaderFooterSpec[]> _sections = [];
    private readonly List<(int Id, string Type, string InnerXml)> _footnotes = [];
    private readonly List<(int Id, string Type, string InnerXml)> _endnotes = [];
    private readonly List<string> _comments = [];
    private readonly List<ChartSpec> _charts = [];
    private readonly List<string[]> _smartArt = [];
    private readonly List<string> _customXml = [];
    private readonly List<string[]> _smartArtDrawings = [];
    private readonly List<OleSpec> _oleObjects = [];
    private HeaderFooterSpec[] _finalSection = [];

    /// <summary>The paragraphs of the glossary document (one building block); null for no glossary.</summary>
    public string? GlossaryXml { get; set; }

    /// <summary>
    /// Extra attributes of the root element of the main document, for example <c>xmlns:w14="..." mc:Ignorable="w14"</c>,
    /// as Word writes them. Null for none.
    /// </summary>
    public string? RootAttributes { get; set; }

    /// <summary>When set, the separator footnote and endnote carry this text (a real separator has none).</summary>
    public string? SeparatorText { get; set; }

    /// <summary>XML-escapes text for element content and attribute values.</summary>
    public static string Escape(string text) => SecurityElement.Escape(text) ?? string.Empty;

    /// <summary>A run with one text node; <paramref name="properties"/> is the content of <c>w:rPr</c>, for example <c>&lt;w:b/&gt;</c>.</summary>
    public static string Run(string text, string? properties = null) =>
        $"<w:r>{(properties is null ? string.Empty : $"<w:rPr>{properties}</w:rPr>")}<w:t xml:space=\"preserve\">{Escape(text)}</w:t></w:r>";

    /// <summary>A paragraph made of the given inline elements.</summary>
    public static string Para(params string[] inlines) => $"<w:p>{string.Concat(inlines)}</w:p>";

    /// <summary>A paragraph with one run.</summary>
    public static string ParaText(string text) => Para(Run(text));

    /// <summary>A paragraph with one run per text: the same value split over runs of different formatting.</summary>
    public static string ParaRuns(params string[] texts) =>
        Para([.. texts.Select((text, i) => Run(text, i % 2 == 0 ? "<w:b/>" : "<w:i/>"))]);

    /// <summary>A table; the rows come from <see cref="Row"/>.</summary>
    public static string Table(params string[] rows) =>
        $"<w:tbl><w:tblPr><w:tblW w:w=\"0\" w:type=\"auto\"/></w:tblPr><w:tblGrid/>{string.Concat(rows)}</w:tbl>";

    /// <summary>A table row.</summary>
    /// <param name="cells">The cells, from <see cref="Cell"/> or <see cref="CellText"/>.</param>
    /// <param name="repeatHeader">True to mark the row "repeat as header row" (<c>w:tblHeader</c>).</param>
    /// <param name="gridBefore">Number of grid columns skipped before the first cell.</param>
    /// <param name="propertiesXml">More <c>w:trPr</c> children, for example a tracked deletion of the row.</param>
    public static string Row(string[] cells, bool repeatHeader = false, int gridBefore = 0, string? propertiesXml = null)
    {
        string properties =
            (gridBefore > 0 ? $"<w:gridBefore w:val=\"{gridBefore}\"/>" : string.Empty)
            + (repeatHeader ? "<w:tblHeader/>" : string.Empty)
            + propertiesXml;
        return $"<w:tr>{(properties.Length == 0 ? string.Empty : $"<w:trPr>{properties}</w:trPr>")}{string.Concat(cells)}</w:tr>";
    }

    /// <summary>A table cell holding block elements.</summary>
    /// <param name="content">Paragraphs and tables.</param>
    /// <param name="span">The <c>gridSpan</c>.</param>
    /// <param name="verticalMerge">Null, <c>restart</c> or <c>continue</c>.</param>
    public static string Cell(string content, int span = 1, string? verticalMerge = null)
    {
        string merge = verticalMerge switch
        {
            null => string.Empty,
            "restart" => "<w:vMerge w:val=\"restart\"/>",
            _ => "<w:vMerge/>",
        };
        string properties = (span > 1 ? $"<w:gridSpan w:val=\"{span}\"/>" : string.Empty) + merge;
        return $"<w:tc>{(properties.Length == 0 ? string.Empty : $"<w:tcPr>{properties}</w:tcPr>")}{content}</w:tc>";
    }

    /// <summary>A table cell with one paragraph of one run.</summary>
    public static string CellText(string text, int span = 1, string? verticalMerge = null) => Cell(ParaText(text), span, verticalMerge);

    /// <summary>A table row of single-paragraph cells.</summary>
    public static string TextRow(params string[] texts) => Row([.. texts.Select(text => CellText(text))]);

    /// <summary>A drawing (picture) with alternative text.</summary>
    public static string Picture(int id, string? description, string? title = null) =>
        $"<w:r><w:drawing><wp:inline><wp:extent cx=\"100\" cy=\"100\"/><wp:docPr id=\"{id}\" name=\"Picture {id}\""
        + (description is null ? string.Empty : $" descr=\"{Escape(description)}\"")
        + (title is null ? string.Empty : $" title=\"{Escape(title)}\"")
        + "/><a:graphic><a:graphicData uri=\"http://schemas.openxmlformats.org/drawingml/2006/picture\"><pic:pic><pic:nvPicPr><pic:cNvPr id=\"0\" name=\"x.png\"/><pic:cNvPicPr/></pic:nvPicPr></pic:pic></a:graphicData></a:graphic></wp:inline></w:drawing></w:r>";

    /// <summary>
    /// A run with a text box drawn as markup compatibility does: the DrawingML shape in <c>mc:Choice</c> and a VML copy in
    /// <c>mc:Fallback</c>, both holding the same paragraphs.
    /// </summary>
    /// <param name="id">Id of the drawing object.</param>
    /// <param name="paragraphs">The paragraphs (and tables) of the text box.</param>
    /// <param name="description">Alternative text of the drawing object, or null.</param>
    public static string TextBox(int id, string paragraphs, string? description = null) =>
        "<w:r><mc:AlternateContent><mc:Choice Requires=\"wps\"><w:drawing><wp:anchor><wp:extent cx=\"100\" cy=\"100\"/>"
        + $"<wp:docPr id=\"{id}\" name=\"Text Box {id}\"{(description is null ? string.Empty : $" descr=\"{Escape(description)}\"")}/>"
        + $"<a:graphic><a:graphicData uri=\"http://schemas.microsoft.com/office/word/2010/wordprocessingShape\"><wps:wsp><wps:txbx><w:txbxContent>{paragraphs}</w:txbxContent></wps:txbx></wps:wsp></a:graphicData></a:graphic></wp:anchor></w:drawing></mc:Choice>"
        + $"<mc:Fallback><w:pict><v:shape id=\"_x0000_s{id}\"><v:textbox><w:txbxContent>{paragraphs}</w:txbxContent></v:textbox></v:shape></w:pict></mc:Fallback></mc:AlternateContent></w:r>";

    /// <summary>A complex field: begin, instruction, separate, result, end, one element per run.</summary>
    public static string ComplexField(string instruction, string result) =>
        "<w:r><w:fldChar w:fldCharType=\"begin\"/></w:r>"
        + $"<w:r><w:instrText xml:space=\"preserve\">{Escape(instruction)}</w:instrText></w:r>"
        + "<w:r><w:fldChar w:fldCharType=\"separate\"/></w:r>"
        + Run(result)
        + "<w:r><w:fldChar w:fldCharType=\"end\"/></w:r>";

    /// <summary>Adds block elements (paragraphs, tables, content controls) to the body.</summary>
    public void Add(params string[] blocks) => _blocks.AddRange(blocks);

    /// <summary>Creates a header part; it is referenced by the sections that list it, or by none (an orphan part).</summary>
    /// <param name="paragraphs">The content of the part.</param>
    /// <param name="type"><c>default</c>, <c>first</c> or <c>even</c>.</param>
    public HeaderFooterSpec Header(string paragraphs, string type = "default") => AddHeaderFooter(isHeader: true, paragraphs, type);

    /// <summary>Creates a footer part; see <see cref="Header"/>.</summary>
    public HeaderFooterSpec Footer(string paragraphs, string type = "default") => AddHeaderFooter(isHeader: false, paragraphs, type);

    /// <summary>
    /// Ends a section: returns an empty paragraph that carries the section properties; add it to the body at the end of
    /// the section. The given parts are referenced in the order listed.
    /// </summary>
    public string SectionBreak(params HeaderFooterSpec[] references)
    {
        _sections.Add(references);
        return $"<w:p><w:pPr>{{{{SECT:{_sections.Count - 1}}}}}</w:pPr></w:p>";
    }

    /// <summary>Sets the references of the last section, the section properties at the end of the body.</summary>
    public void FinalSection(params HeaderFooterSpec[] references) => _finalSection = references;

    /// <summary>Adds a footnote.</summary>
    /// <param name="id">The <c>w:id</c>.</param>
    /// <param name="paragraphs">The paragraphs of the note.</param>
    /// <param name="type">Null for a normal note, or <c>separator</c> / <c>continuationSeparator</c>.</param>
    public void AddFootnote(int id, string paragraphs, string? type = null) => _footnotes.Add((id, type ?? "normal", paragraphs));

    /// <summary>Adds an endnote; see <see cref="AddFootnote"/>.</summary>
    public void AddEndnote(int id, string paragraphs, string? type = null) => _endnotes.Add((id, type ?? "normal", paragraphs));

    /// <summary>Adds a comment (the author is a fake name that is not read).</summary>
    public void AddComment(string paragraphs) => _comments.Add(paragraphs);

    /// <summary>Adds a chart part to the main document, or to a header or footer.</summary>
    /// <param name="title">The chart title.</param>
    /// <param name="axisTitle">The title of the category axis.</param>
    /// <param name="userShapeText">The text of a text box drawn in the chart, or null.</param>
    /// <param name="host">The header or footer that holds the chart, or null for the main document.</param>
    /// <param name="cachedCategory">When set, the category refers to a sheet range and this is its cached value.</param>
    /// <param name="workbookContent">When set, the chart carries an embedded workbook with this content.</param>
    public void AddChart(
        string title, string axisTitle, string? userShapeText = null, HeaderFooterSpec? host = null, string? cachedCategory = null, string? workbookContent = null) =>
        _charts.Add(new ChartSpec(title, axisTitle, userShapeText, host, cachedCategory, workbookContent));

    /// <summary>Adds a SmartArt data part with one paragraph per text.</summary>
    public void AddSmartArt(params string[] paragraphs) => _smartArt.Add(paragraphs);

    /// <summary>
    /// An embedded OLE object: a run with the preview picture and the <c>o:OLEObject</c> element. The embedded file and the
    /// picture are created as parts of whichever part holds the run (the body, or a header or footer). The text is the
    /// content of the embedded file, for tests that look for a value that must not survive.
    /// </summary>
    /// <param name="name">Names the object; the same name in one part is one object.</param>
    /// <param name="content">The content of the embedded file (fake data).</param>
    /// <param name="asPackage">True for an embedded package (a workbook), false for an old-style binary object.</param>
    public string OleObject(string name, string content, bool asPackage = false)
    {
        _oleObjects.Add(new OleSpec(name, content, asPackage));
        return $"<w:r><w:object w:dxaOrig=\"1000\" w:dyaOrig=\"1000\"><v:shape id=\"_x0000_i_{name}\" type=\"#_x0000_t75\" style=\"width:50pt;height:50pt\">"
            + $"<v:imagedata r:id=\"{{{{IMG:{name}}}}}\" o:title=\"\"/></v:shape>"
            + $"<o:OLEObject Type=\"Embed\" ProgID=\"{(asPackage ? "Excel.Sheet.12" : "Package")}\" ShapeID=\"_x0000_i_{name}\" DrawAspect=\"Content\" ObjectID=\"_1\" r:id=\"{{{{OLE:{name}}}}}\"/></w:object></w:r>";
    }

    /// <summary>An OLE object that links to a file (the relationship is external) instead of embedding it.</summary>
    /// <param name="name">Names the object.</param>
    /// <param name="target">The address of the linked file (fake data).</param>
    public string LinkedOleObject(string name, string target)
    {
        _oleObjects.Add(new OleSpec(name, target, AsPackage: false, Linked: true));
        return $"<w:r><w:object w:dxaOrig=\"1000\" w:dyaOrig=\"1000\"><v:shape id=\"_x0000_i_{name}\" type=\"#_x0000_t75\" style=\"width:50pt;height:50pt\">"
            + $"<v:imagedata r:id=\"{{{{IMG:{name}}}}}\" o:title=\"\"/></v:shape>"
            + $"<o:OLEObject Type=\"Link\" ProgID=\"Excel.Sheet.12\" ShapeID=\"_x0000_i_{name}\" DrawAspect=\"Content\" r:id=\"{{{{OLE:{name}}}}}\"/></w:object></w:r>";
    }

    /// <summary>Adds the drawing part that a SmartArt keeps for older readers (a copy of the text of its data part).</summary>
    public void AddSmartArtDrawing(params string[] paragraphs) => _smartArtDrawings.Add(paragraphs);

    /// <summary>Adds a custom XML part; the XML is stored as given.</summary>
    public void AddCustomXml(string xml) => _customXml.Add(xml);

    /// <summary>Writes the document to a file and returns its path.</summary>
    /// <param name="path">Where to write; an existing file is replaced.</param>
    public string Save(string path)
    {
        using (var document = WordprocessingDocument.Create(path, DocumentFormat.OpenXml.WordprocessingDocumentType.Document))
        {
            MainDocumentPart main = document.AddMainDocumentPart();

            var ids = new Dictionary<HeaderFooterSpec, string>(ReferenceEqualityComparer.Instance);
            var parts = new Dictionary<HeaderFooterSpec, OpenXmlPart>(ReferenceEqualityComparer.Instance);
            foreach (HeaderFooterSpec spec in _headerFooters)
            {
                OpenXmlPart part = spec.IsHeader ? main.AddNewPart<HeaderPart>() : main.AddNewPart<FooterPart>();
                string root = spec.IsHeader ? "hdr" : "ftr";
                Feed(part, $"{XmlHeader}<w:{root} {Namespaces}>{spec.InnerXml}</w:{root}>");
                ids[spec] = main.GetIdOfPart(part);
                parts[spec] = part;
            }

            if (_footnotes.Count > 0)
            {
                Feed(main.AddNewPart<FootnotesPart>(), NotesXml("footnotes", "footnote", _footnotes));
            }

            if (_endnotes.Count > 0)
            {
                Feed(main.AddNewPart<EndnotesPart>(), NotesXml("endnotes", "endnote", _endnotes));
            }

            if (_comments.Count > 0)
            {
                var comments = new StringBuilder($"{XmlHeader}<w:comments {Namespaces}>");
                for (int i = 0; i < _comments.Count; i++)
                {
                    comments.Append(CultureInfo.InvariantCulture, $"<w:comment w:id=\"{i}\" w:author=\"Test Author\" w:initials=\"TA\">{_comments[i]}</w:comment>");
                }

                Feed(main.AddNewPart<WordprocessingCommentsPart>(), comments.Append("</w:comments>").ToString());
            }

            if (GlossaryXml is not null)
            {
                GlossaryDocumentPart glossary = main.AddNewPart<GlossaryDocumentPart>();
                Feed(
                    glossary,
                    $"{XmlHeader}<w:glossaryDocument {Namespaces}><w:docParts><w:docPart><w:docPartPr><w:name w:val=\"Block1\"/></w:docPartPr><w:docPartBody>{GlossaryXml}</w:docPartBody></w:docPart></w:docParts></w:glossaryDocument>");
            }

            foreach (ChartSpec chart in _charts)
            {
                OpenXmlPartContainer host = chart.Host is { } spec ? parts[spec] : main;
                ChartPart chartPart = host.AddNewPart<ChartPart>();
                string? userShapes = null;
                if (chart.UserShapeText is { } userShapeText)
                {
                    ChartDrawingPart drawing = chartPart.AddNewPart<ChartDrawingPart>();
                    Feed(drawing, UserShapesXml(userShapeText));
                    userShapes = chartPart.GetIdOfPart(drawing);
                }

                string? workbook = null;
                if (chart.WorkbookContent is { } workbookContent)
                {
                    EmbeddedPackagePart embedded = chartPart.AddNewPart<EmbeddedPackagePart>("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet");
                    FeedBytes(embedded, Encoding.UTF8.GetBytes(workbookContent));
                    workbook = chartPart.GetIdOfPart(embedded);
                }

                Feed(chartPart, ChartXml(chart, userShapes, workbook));
            }

            foreach (string[] paragraphs in _smartArt)
            {
                Feed(main.AddNewPart<DiagramDataPart>(), SmartArtXml(paragraphs));
            }

            foreach (string[] paragraphs in _smartArtDrawings)
            {
                Feed(main.AddNewPart<DiagramPersistLayoutPart>(), SmartArtDrawingXml(paragraphs));
            }

            foreach (string xml in _customXml)
            {
                Feed(main.AddCustomXmlPart(CustomXmlPartType.CustomXml), xml);
            }

            string sections = string.Concat(_blocks);
            for (int i = 0; i < _sections.Count; i++)
            {
                sections = sections.Replace($"{{{{SECT:{i}}}}}", SectionXml(_sections[i], ids), StringComparison.Ordinal);
            }

            Feed(main, $"{XmlHeader}<w:document {Namespaces}{(RootAttributes is null ? string.Empty : " " + RootAttributes)}><w:body>{sections}{SectionXml(_finalSection, ids)}</w:body></w:document>");
        }

        return path;
    }

    private static string SectionXml(HeaderFooterSpec[] references, Dictionary<HeaderFooterSpec, string> ids)
    {
        var builder = new StringBuilder("<w:sectPr>");
        foreach (HeaderFooterSpec reference in references)
        {
            builder.Append(CultureInfo.InvariantCulture, $"<w:{(reference.IsHeader ? "header" : "footer")}Reference w:type=\"{reference.Type}\" r:id=\"{ids[reference]}\"/>");
        }

        return builder.Append("<w:pgSz w:w=\"12240\" w:h=\"15840\"/></w:sectPr>").ToString();
    }

    private HeaderFooterSpec AddHeaderFooter(bool isHeader, string paragraphs, string type)
    {
        var spec = new HeaderFooterSpec(isHeader, type, paragraphs);
        _headerFooters.Add(spec);
        return spec;
    }

    private string NotesXml(string root, string item, List<(int Id, string Type, string InnerXml)> notes)
    {
        string separatorText = SeparatorText is null ? string.Empty : Run(SeparatorText);
        var builder = new StringBuilder($"{XmlHeader}<w:{root} {Namespaces}>");
        builder.Append(CultureInfo.InvariantCulture, $"<w:{item} w:type=\"separator\" w:id=\"-1\"><w:p><w:r><w:separator/></w:r>{separatorText}</w:p></w:{item}>");
        builder.Append(CultureInfo.InvariantCulture, $"<w:{item} w:type=\"continuationSeparator\" w:id=\"0\"><w:p><w:r><w:continuationSeparator/></w:r>{separatorText}</w:p></w:{item}>");
        foreach ((int id, string type, string inner) in notes)
        {
            string typeAttribute = type == "normal" ? string.Empty : $" w:type=\"{type}\"";
            builder.Append(CultureInfo.InvariantCulture, $"<w:{item}{typeAttribute} w:id=\"{id}\">{inner}</w:{item}>");
        }

        return builder.Append(CultureInfo.InvariantCulture, $"</w:{root}>").ToString();
    }

    private static string ChartXml(ChartSpec chart, string? userShapesId, string? workbookId)
    {
        static string Title(string text) =>
            $"<c:title><c:tx><c:rich><a:bodyPr/><a:lstStyle/><a:p><a:r><a:rPr lang=\"en-US\"/><a:t>{Escape(text)}</a:t></a:r></a:p></c:rich></c:tx><c:overlay val=\"0\"/></c:title>";

        return XmlHeader
            + $"<c:chartSpace xmlns:c=\"http://schemas.openxmlformats.org/drawingml/2006/chart\" xmlns:a=\"http://schemas.openxmlformats.org/drawingml/2006/main\" xmlns:r=\"{RelationshipsNamespace}\">"
            + "<c:chart>" + Title(chart.Title) + "<c:autoTitleDeleted val=\"0\"/><c:plotArea><c:layout/>"
            + "<c:barChart><c:barDir val=\"col\"/><c:grouping val=\"clustered\"/><c:varyColors val=\"0\"/><c:ser><c:idx val=\"0\"/><c:order val=\"0\"/>"
            + (chart.CachedCategory is { } cached
                ? $"<c:cat><c:strRef><c:f>Sheet1!$A$2</c:f><c:strCache><c:ptCount val=\"1\"/><c:pt idx=\"0\"><c:v>{Escape(cached)}</c:v></c:pt></c:strCache></c:strRef></c:cat>"
                : "<c:cat><c:strLit><c:ptCount val=\"1\"/><c:pt idx=\"0\"><c:v>Cached category</c:v></c:pt></c:strLit></c:cat>")
            + "<c:val><c:numLit><c:ptCount val=\"1\"/><c:pt idx=\"0\"><c:v>10</c:v></c:pt></c:numLit></c:val>"
            + "</c:ser><c:axId val=\"1\"/><c:axId val=\"2\"/></c:barChart>"
            + "<c:catAx><c:axId val=\"1\"/><c:scaling><c:orientation val=\"minMax\"/></c:scaling><c:delete val=\"0\"/><c:axPos val=\"b\"/>" + Title(chart.AxisTitle) + "<c:crossAx val=\"2\"/></c:catAx>"
            + "<c:valAx><c:axId val=\"2\"/><c:scaling><c:orientation val=\"minMax\"/></c:scaling><c:delete val=\"0\"/><c:axPos val=\"l\"/><c:crossAx val=\"1\"/></c:valAx>"
            + "</c:plotArea><c:plotVisOnly val=\"1\"/></c:chart>"
            + (userShapesId is null ? string.Empty : $"<c:userShapes r:id=\"{userShapesId}\"/>")
            + (workbookId is null ? string.Empty : $"<c:externalData r:id=\"{workbookId}\"><c:autoUpdate val=\"0\"/></c:externalData>")
            + "</c:chartSpace>";
    }

    private static string UserShapesXml(string text) =>
        XmlHeader
        + "<c:userShapes xmlns:c=\"http://schemas.openxmlformats.org/drawingml/2006/chart\" xmlns:cdr=\"http://schemas.openxmlformats.org/drawingml/2006/chartDrawing\" xmlns:a=\"http://schemas.openxmlformats.org/drawingml/2006/main\">"
        + "<cdr:relSizeAnchor><cdr:from><cdr:x>0</cdr:x><cdr:y>0</cdr:y></cdr:from><cdr:to><cdr:x>0.5</cdr:x><cdr:y>0.5</cdr:y></cdr:to>"
        + "<cdr:sp macro=\"\" textlink=\"\"><cdr:nvSpPr><cdr:cNvPr id=\"2\" name=\"TextBox 1\"/><cdr:cNvSpPr txBox=\"1\"/></cdr:nvSpPr>"
        + "<cdr:spPr><a:xfrm><a:off x=\"0\" y=\"0\"/><a:ext cx=\"100\" cy=\"100\"/></a:xfrm><a:prstGeom prst=\"rect\"><a:avLst/></a:prstGeom></cdr:spPr>"
        + $"<cdr:txBody><a:bodyPr/><a:lstStyle/><a:p><a:r><a:rPr lang=\"en-US\"/><a:t>{Escape(text)}</a:t></a:r></a:p></cdr:txBody></cdr:sp></cdr:relSizeAnchor></c:userShapes>";

    private static string SmartArtXml(string[] paragraphs)
    {
        const string DiagramNamespace = "http://schemas.openxmlformats.org/drawingml/2006/diagram";
        var data = new StringBuilder(XmlHeader);
        data.Append(CultureInfo.InvariantCulture, $"<dgm:dataModel xmlns:dgm=\"{DiagramNamespace}\" xmlns:a=\"http://schemas.openxmlformats.org/drawingml/2006/main\"><dgm:ptLst>");
        data.Append("<dgm:pt modelId=\"0\" type=\"doc\"><dgm:prSet/><dgm:spPr/><dgm:t><a:bodyPr/><a:lstStyle/><a:p><a:endParaRPr lang=\"en-US\"/></a:p></dgm:t></dgm:pt>");
        for (int i = 0; i < paragraphs.Length; i++)
        {
            data.Append(CultureInfo.InvariantCulture, $"<dgm:pt modelId=\"{i + 1}\"><dgm:prSet/><dgm:spPr/><dgm:t><a:bodyPr/><a:lstStyle/><a:p><a:r><a:rPr lang=\"en-US\"/><a:t>{Escape(paragraphs[i])}</a:t></a:r></a:p></dgm:t></dgm:pt>");
        }

        return data.Append("</dgm:ptLst><dgm:cxnLst/><dgm:bg/><dgm:whole/></dgm:dataModel>").ToString();
    }

    private static string SmartArtDrawingXml(string[] paragraphs)
    {
        var drawing = new StringBuilder(XmlHeader);
        drawing.Append("<dsp:drawing xmlns:dsp=\"http://schemas.microsoft.com/office/drawing/2008/diagram\" xmlns:dgm=\"http://schemas.openxmlformats.org/drawingml/2006/diagram\" xmlns:a=\"http://schemas.openxmlformats.org/drawingml/2006/main\"><dsp:spTree>");
        drawing.Append("<dsp:nvGrpSpPr><dsp:cNvPr id=\"0\" name=\"\"/><dsp:cNvGrpSpPr/></dsp:nvGrpSpPr><dsp:grpSpPr/>");
        for (int i = 0; i < paragraphs.Length; i++)
        {
            drawing.Append(CultureInfo.InvariantCulture, $"<dsp:sp modelId=\"{i + 1}\"><dsp:nvSpPr><dsp:cNvPr id=\"0\" name=\"\"/><dsp:cNvSpPr/></dsp:nvSpPr><dsp:spPr/>");
            drawing.Append(CultureInfo.InvariantCulture, $"<dsp:txBody><a:bodyPr/><a:lstStyle/><a:p><a:r><a:rPr lang=\"en-US\"/><a:t>{Escape(paragraphs[i])}</a:t></a:r></a:p></dsp:txBody></dsp:sp>");
        }

        return drawing.Append("</dsp:spTree></dsp:drawing>").ToString();
    }

    private static void FeedBytes(OpenXmlPart part, byte[] bytes)
    {
        using var stream = new MemoryStream(bytes);
        part.FeedData(stream);
    }

    // The preview picture of an OLE object: a 1x1 PNG.
    private static readonly byte[] _pngBytes = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNkYPhfDwAChwGA60e6kgAAAABJRU5ErkJggg==");

    // Creates the parts of the OLE objects that the XML of a part refers to, and turns the tokens into relationship ids.
    private string ResolveOleTokens(OpenXmlPart part, string xml)
    {
        foreach (OleSpec ole in _oleObjects)
        {
            string objectToken = $"{{{{OLE:{ole.Name}}}}}";
            if (!xml.Contains(objectToken, StringComparison.Ordinal))
            {
                continue;
            }

            string objectId;
            if (ole.Linked)
            {
                objectId = part.AddExternalRelationship("http://schemas.openxmlformats.org/officeDocument/2006/relationships/oleObject", new Uri(ole.Content, UriKind.RelativeOrAbsolute)).Id;
            }
            else
            {
                OpenXmlPart embedded = ole.AsPackage
                    ? part.AddNewPart<EmbeddedPackagePart>("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet")
                    : part.AddNewPart<EmbeddedObjectPart>("application/vnd.openxmlformats-officedocument.oleObject");
                FeedBytes(embedded, Encoding.UTF8.GetBytes(ole.Content));
                objectId = part.GetIdOfPart(embedded);
            }

            ImagePart image = part.AddNewPart<ImagePart>("image/png");
            FeedBytes(image, _pngBytes);
            xml = xml.Replace(objectToken, objectId, StringComparison.Ordinal)
                .Replace($"{{{{IMG:{ole.Name}}}}}", part.GetIdOfPart(image), StringComparison.Ordinal);
        }

        return xml;
    }

    // Writes the XML into a part, first turning each {{LINK:target}} into a hyperlink relationship of that part.
    private void Feed(OpenXmlPart part, string xml)
    {
        var relationships = new Dictionary<string, string>(StringComparer.Ordinal);
        string resolved = LinkToken().Replace(xml, match =>
        {
            string target = match.Groups[1].Value;
            if (!relationships.TryGetValue(target, out string? id))
            {
                id = part.AddHyperlinkRelationship(new Uri(target, UriKind.RelativeOrAbsolute), isExternal: true).Id;
                relationships[target] = id;
            }

            return id;
        });

        using var stream = new MemoryStream(new UTF8Encoding(false).GetBytes(ResolveOleTokens(part, resolved)));
        part.FeedData(stream);
    }

    [GeneratedRegex(@"\{\{LINK:(.+?)\}\}")]
    private static partial Regex LinkToken();

    /// <summary>A header or footer part to create.</summary>
    internal sealed class HeaderFooterSpec(bool isHeader, string type, string innerXml)
    {
        /// <summary>True for a header, false for a footer.</summary>
        public bool IsHeader { get; } = isHeader;

        /// <summary><c>default</c>, <c>first</c> or <c>even</c>.</summary>
        public string Type { get; } = type;

        /// <summary>The paragraphs of the part.</summary>
        public string InnerXml { get; } = innerXml;
    }

    private sealed record ChartSpec(
        string Title, string AxisTitle, string? UserShapeText, HeaderFooterSpec? Host, string? CachedCategory, string? WorkbookContent);

    private sealed record OleSpec(string Name, string Content, bool AsPackage, bool Linked = false);
}
