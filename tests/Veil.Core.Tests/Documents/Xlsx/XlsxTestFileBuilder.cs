using System.Globalization;
using System.Security;
using System.Text;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;

namespace Veil.Core.Tests.Documents.Xlsx;

/// <summary>
/// Generates small .xlsx files full of fake data for tests, so no binary file is committed. The XML of each part is
/// written by hand so the tests control exactly what is stored (shared strings, cached formula results, caches of
/// charts and pivot tables). Every kind of part the xlsx handler reads can be added.
/// </summary>
internal sealed class XlsxTestFileBuilder
{
    /// <summary>Style 0: General.</summary>
    public const uint StyleGeneral = 0;

    /// <summary>Style 1: built-in date format 14.</summary>
    public const uint StyleDateBuiltIn = 1;

    /// <summary>Style 2: custom date format <c>dd/mm/yyyy</c>.</summary>
    public const uint StyleDateCustom = 2;

    /// <summary>Style 3: bold font, General number format.</summary>
    public const uint StyleBold = 3;

    /// <summary>Style 4: custom number format with a quoted d (currency, not a date).</summary>
    public const uint StyleCurrency = 4;

    /// <summary>Style 5: custom date format with a locale part.</summary>
    public const uint StyleDateLocale = 5;

    /// <summary>Style 6: scientific format (E+ is not a date token).</summary>
    public const uint StyleScientific = 6;

    /// <summary>Style 7: elapsed time <c>[h]:mm:ss</c>.</summary>
    public const uint StyleElapsed = 7;

    private const string MainNamespace = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
    private const string RelationshipsNamespace = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    private const string XmlHeader = "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>";

    private readonly List<string> _sharedStrings = [];
    private readonly List<SheetSpec> _sheets = [];

    /// <summary>When true (default) the workbook gets a calculation chain part.</summary>
    public bool IncludeCalcChain { get; set; } = true;

    /// <summary>When set, the workbook links to another workbook and caches these values from it (a text and a number).</summary>
    public string? ExternalLinkCachedText { get; set; }

    /// <summary>When set, the <c>definedName</c> elements (inside a <c>definedNames</c> element) of the workbook.</summary>
    public string? DefinedNamesXml { get; set; }

    /// <summary>When true the workbook counts dates from 1904 (<c>workbookPr date1904</c>), like old Excel for Mac files.</summary>
    public bool Date1904 { get; set; }

    /// <summary>When true the pivot cache has two grouped fields (group items, discrete and range properties).</summary>
    public bool PivotFieldGroups { get; set; }

    /// <summary>Adds a sheet and returns it for filling.</summary>
    /// <param name="name">Sheet name.</param>
    /// <param name="state">Null for visible, or <c>hidden</c> / <c>veryHidden</c>.</param>
    public SheetSpec AddSheet(string name, string? state = null)
    {
        var sheet = new SheetSpec(name, state);
        _sheets.Add(sheet);
        return sheet;
    }

    /// <summary>Adds a chart sheet (a sheet that holds only a chart).</summary>
    public SheetSpec AddChartSheet(string name, ChartSpec chart)
    {
        var sheet = new SheetSpec(name, state: null) { ChartSheetChart = chart };
        _sheets.Add(sheet);
        return sheet;
    }

    /// <summary>XML-escapes text for element content and attribute values.</summary>
    public static string Escape(string text) => SecurityElement.Escape(text) ?? string.Empty;

    /// <summary>A shared-string cell; identical texts share one table entry, like Excel does.</summary>
    public string Shared(string reference, string text, uint style = StyleGeneral)
    {
        string item = $"<t xml:space=\"preserve\">{Escape(text)}</t>";
        int index = _sharedStrings.IndexOf(item);
        if (index < 0)
        {
            index = _sharedStrings.Count;
            _sharedStrings.Add(item);
        }

        return $"<c r=\"{reference}\" s=\"{style}\" t=\"s\"><v>{index}</v></c>";
    }

    /// <summary>A shared-string cell whose item is rich text made of formatted runs.</summary>
    public string SharedRich(string reference, params string[] runs)
    {
        var item = new StringBuilder();
        for (int i = 0; i < runs.Length; i++)
        {
            string font = i % 2 == 0 ? "<b/>" : "<i/>";
            item.Append(CultureInfo.InvariantCulture, $"<r><rPr>{font}<sz val=\"11\"/></rPr><t xml:space=\"preserve\">{Escape(runs[i])}</t></r>");
        }

        return SharedItem(reference, item.ToString());
    }

    /// <summary>A shared-string cell whose item also carries a phonetic (furigana) run that must not be read as text.</summary>
    public string SharedWithPhonetic(string reference, string text, string phonetic) =>
        SharedItem(reference, $"<t>{Escape(text)}</t><rPh sb=\"0\" eb=\"1\"><t>{Escape(phonetic)}</t></rPh>");

    /// <summary>An inline-string cell.</summary>
    public static string Inline(string reference, string text, uint style = StyleGeneral) =>
        $"<c r=\"{reference}\" s=\"{style}\" t=\"inlineStr\"><is><t xml:space=\"preserve\">{Escape(text)}</t></is></c>";

    /// <summary>An inline-string cell made of formatted runs.</summary>
    public static string InlineRich(string reference, params string[] runs)
    {
        var item = new StringBuilder();
        foreach (string run in runs)
        {
            item.Append(CultureInfo.InvariantCulture, $"<r><rPr><b/></rPr><t xml:space=\"preserve\">{Escape(run)}</t></r>");
        }

        return $"<c r=\"{reference}\" t=\"inlineStr\"><is>{item}</is></c>";
    }

    /// <summary>A numeric cell holding the number exactly as stored.</summary>
    public static string Number(string reference, string value, uint style = StyleGeneral) =>
        $"<c r=\"{reference}\" s=\"{style}\"><v>{value}</v></c>";

    /// <summary>A cell whose text is stored directly in its value (type str, no formula).</summary>
    public static string StringValue(string reference, string text) =>
        $"<c r=\"{reference}\" t=\"str\"><v>{Escape(text)}</v></c>";

    /// <summary>A boolean cell.</summary>
    public static string Boolean(string reference, bool value) =>
        $"<c r=\"{reference}\" t=\"b\"><v>{(value ? 1 : 0)}</v></c>";

    /// <summary>An error cell.</summary>
    public static string ErrorCell(string reference) => $"<c r=\"{reference}\" t=\"e\"><v>#N/A</v></c>";

    /// <summary>A cell with an ISO 8601 date (type d).</summary>
    public static string IsoDate(string reference, string value) => $"<c r=\"{reference}\" t=\"d\"><v>{value}</v></c>";

    /// <summary>A formula cell with its stored result.</summary>
    /// <param name="reference">Cell reference.</param>
    /// <param name="formula">Formula text, without the leading <c>=</c>.</param>
    /// <param name="cachedValue">The stored result.</param>
    /// <param name="cachedIsText">True when the result is text (type str).</param>
    public static string Formula(string reference, string formula, string cachedValue, bool cachedIsText = true) =>
        $"<c r=\"{reference}\"{(cachedIsText ? " t=\"str\"" : string.Empty)}><f>{Escape(formula)}</f><v>{Escape(cachedValue)}</v></c>";

    /// <summary>The standard sample: every kind of part the reader supports, a pivot table and a chart (used by the writer tests too).</summary>
    public static XlsxTestFileBuilder CreateFullSample()
    {
        var builder = new XlsxTestFileBuilder();

        SheetSpec data = builder.AddSheet("Data");
        data.ColumnsXml = "<cols><col min=\"7\" max=\"7\" width=\"20\" customWidth=\"1\" hidden=\"1\"/></cols>";
        data.AddRow(1, builder.Shared("A1", "Customer report"));
        data.AddRow(2, builder.Shared("A2", "Name"), builder.Shared("B2", "Phone"), builder.Shared("C2", "Email"));
        data.AddRow(
            3,
            builder.Shared("A3", "Nguyen Van A", StyleBold),
            Number("B3", "912345678"),
            Inline("C3", "a.nguyen@example.com"),
            Number("D3", "45000", StyleDateBuiltIn),
            Boolean("E3", true),
            ErrorCell("F3"),
            builder.Shared("G3", "Hidden column text"),
            Formula("H3", "CONCATENATE(\"Mr \"\"A\"\" \",A3)", "Mr \"A\" Nguyen Van A"),
            Formula("I3", "B3*2", "1824691356", cachedIsText: false));
        data.AddRow(
            4,
            builder.Shared("A4", "Nguyen Van A"),
            builder.Shared("B4", "0987654321"),
            builder.SharedRich("C4", "tran.b@", "example.com"));
        data.AddHiddenRow(5, builder.Shared("A5", "Hidden row person"));
        data.DataValidations.Add("<dataValidation type=\"list\" allowBlank=\"1\" showInputMessage=\"1\" showErrorMessage=\"1\" sqref=\"A3:A10\"><formula1>\"Alpha,Beta,Gamma\"</formula1></dataValidation>");
        data.HeaderFooterXml = "<oddHeader>&amp;LPhone 0912345678&amp;CPage &amp;P</oddHeader><evenFooter>Even footer text</evenFooter><firstHeader>First header text</firstHeader>";
        data.Notes.Add(("B3", "Note: call 0912345678"));
        data.ThreadedComments.Add(("C3", "Threaded: write to a.nguyen@example.com"));
        data.ThreadedComments.Add(("C3", "Reply text"));
        data.DrawingParagraphs.AddRange(["Text box line 1", "Text box ||line 2"]);
        data.AlternateContentParagraph = "Alternate content text";
        data.Chart = new ChartSpec("Chart title text", "Axis title text", "Chart text box", EmbeddedWorkbook: true);
        data.AlternateContentAltText = "Alternate alt text 0987654321";
        data.AltTextShapes.Add(("Photo of Nguyen Van A phone 0912345678", "Customer photo"));
        data.SmartArtParagraphs.AddRange(["Org chart: Nguyen Van A", "Second node"]);
        data.Tables.Add(new TableSpec("Customers", "A2:C4", ["Name", "Phone", "Email"]));
        data.Hyperlinks.Add(new HyperlinkSpec("C3", Target: "mailto:a.nguyen@example.com", Tooltip: "Write to a.nguyen@example.com", Display: "a.nguyen@example.com"));
        data.Hyperlinks.Add(new HyperlinkSpec("A3", Target: "https://example.com/profile/0912345678", Display: "Open profile"));
        data.Hyperlinks.Add(new HyperlinkSpec("A1", Location: "Pivot!A1"));

        SheetSpec pivot = builder.AddSheet("Pivot");
        pivot.AddRow(3, builder.Shared("A3", "Row Labels"), builder.Shared("B3", "Sum of Amount"));
        pivot.AddRow(4, builder.Shared("A4", "Nguyen Van A"), Number("B4", "10"));
        pivot.AddRow(5, builder.Shared("A5", "Tran Thi B"), Number("B5", "20"));
        pivot.HasPivotTable = true;

        SheetSpec hidden = builder.AddSheet("Secret", "hidden");
        hidden.AddRow(1, builder.Shared("A1", "Hidden sheet text"));

        return builder;
    }

    /// <summary>Writes the workbook to a file and returns its path.</summary>
    /// <param name="path">Where to write; an existing file is replaced.</param>
    public string Save(string path)
    {
        using (var document = SpreadsheetDocument.Create(path, SpreadsheetDocumentType.Workbook))
        {
            WorkbookPart workbookPart = document.AddWorkbookPart();
            Feed(workbookPart.AddNewPart<WorkbookStylesPart>(), StylesXml);

            PivotTableCacheDefinitionPart? cachePart = null;
            if (_sheets.Exists(sheet => sheet.HasPivotTable))
            {
                cachePart = workbookPart.AddNewPart<PivotTableCacheDefinitionPart>();
                PivotTableCacheRecordsPart recordsPart = cachePart.AddNewPart<PivotTableCacheRecordsPart>();
                Feed(recordsPart, PivotCacheRecordsXml);
                Feed(cachePart, PivotCacheDefinitionXml(cachePart.GetIdOfPart(recordsPart), PivotFieldGroups));
            }

            if (_sheets.Exists(sheet => sheet.ThreadedComments.Count > 0))
            {
                Feed(workbookPart.AddNewPart<WorkbookPersonPart>(), PersonListXml);
            }

            var sheetEntries = new StringBuilder();
            for (int i = 0; i < _sheets.Count; i++)
            {
                SheetSpec sheet = _sheets[i];
                OpenXmlPart sheetPart;
                if (sheet.ChartSheetChart is { } chartSheetChart)
                {
                    ChartsheetPart chartsheetPart = workbookPart.AddNewPart<ChartsheetPart>();
                    DrawingsPart chartDrawings = chartsheetPart.AddNewPart<DrawingsPart>();
                    ChartPart chartPart = chartDrawings.AddNewPart<ChartPart>();
                    Feed(chartPart, ChartXml(chartSheetChart, AddUserShapes(chartPart, chartSheetChart), AddEmbeddedWorkbook(chartPart, chartSheetChart)));
                    Feed(chartDrawings, DrawingXml(sheet, chartDrawings.GetIdOfPart(chartPart), null));
                    Feed(chartsheetPart, $"{XmlHeader}<chartsheet xmlns=\"{MainNamespace}\" xmlns:r=\"{RelationshipsNamespace}\"><drawing r:id=\"{chartsheetPart.GetIdOfPart(chartDrawings)}\"/></chartsheet>");
                    sheetPart = chartsheetPart;
                }
                else
                {
                    WorksheetPart worksheetPart = workbookPart.AddNewPart<WorksheetPart>();
                    SheetPartIds ids = AddSheetParts(worksheetPart, sheet, cachePart);
                    Feed(worksheetPart, sheet.RawXml ?? WorksheetXml(sheet, ids));
                    sheetPart = worksheetPart;
                }

                string state = sheet.State is null ? string.Empty : $" state=\"{sheet.State}\"";
                sheetEntries.Append(CultureInfo.InvariantCulture, $"<sheet name=\"{Escape(sheet.Name)}\" sheetId=\"{i + 1}\"{state} r:id=\"{workbookPart.GetIdOfPart(sheetPart)}\"/>");
            }

            SharedStringTablePart sharedStringsPart = workbookPart.AddNewPart<SharedStringTablePart>();
            Feed(sharedStringsPart, SharedStringsXml());

            if (IncludeCalcChain)
            {
                Feed(workbookPart.AddNewPart<CalculationChainPart>(), $"{XmlHeader}<calcChain xmlns=\"{MainNamespace}\"><c r=\"H3\" i=\"1\"/><c r=\"I3\"/></calcChain>");
            }

            string externalReferences = string.Empty;
            if (ExternalLinkCachedText is { } linkedText)
            {
                ExternalWorkbookPart externalPart = workbookPart.AddNewPart<ExternalWorkbookPart>();
                externalPart.AddExternalRelationship("http://schemas.openxmlformats.org/officeDocument/2006/relationships/externalLinkPath", new Uri("file:///C:/Other/Linked.xlsx"), "rId1");
                Feed(
                    externalPart,
                    $"{XmlHeader}<externalLink xmlns=\"{MainNamespace}\" xmlns:r=\"{RelationshipsNamespace}\"><externalBook r:id=\"rId1\"><sheetNames><sheetName val=\"Other\"/></sheetNames><definedNames><definedName name=\"LinkedName\" refersTo=\"[1]Other!$A$1\"/></definedNames>"
                    + $"<sheetDataSet><sheetData sheetId=\"0\"><row r=\"1\"><cell r=\"A1\" t=\"str\"><v>{Escape(linkedText)}</v></cell><cell r=\"B1\"><v>4242</v></cell></row></sheetData></sheetDataSet></externalBook></externalLink>");
                externalReferences = $"<externalReferences><externalReference r:id=\"{workbookPart.GetIdOfPart(externalPart)}\"/></externalReferences>";
            }

            string pivotCaches = cachePart is null
                ? string.Empty
                : $"<pivotCaches><pivotCache cacheId=\"1\" r:id=\"{workbookPart.GetIdOfPart(cachePart)}\"/></pivotCaches>";
            Feed(
                workbookPart,
                $"{XmlHeader}<workbook xmlns=\"{MainNamespace}\" xmlns:r=\"{RelationshipsNamespace}\">{(Date1904 ? "<workbookPr date1904=\"1\"/>" : string.Empty)}<sheets>{sheetEntries}</sheets>{externalReferences}{(DefinedNamesXml is null ? string.Empty : $"<definedNames>{DefinedNamesXml}</definedNames>")}<calcPr calcId=\"191029\"/>{pivotCaches}</workbook>");
        }

        return path;
    }

    private static void Feed(OpenXmlPart part, string xml)
    {
        using var stream = new MemoryStream(new UTF8Encoding(false).GetBytes(xml));
        part.FeedData(stream);
    }

    private string SharedItem(string reference, string itemXml)
    {
        int index = _sharedStrings.Count;
        _sharedStrings.Add(itemXml);
        return $"<c r=\"{reference}\" t=\"s\"><v>{index}</v></c>";
    }

    private string SharedStringsXml()
    {
        var builder = new StringBuilder(XmlHeader);
        builder.Append(CultureInfo.InvariantCulture, $"<sst xmlns=\"{MainNamespace}\" count=\"{_sharedStrings.Count}\" uniqueCount=\"{_sharedStrings.Count}\">");
        foreach (string item in _sharedStrings)
        {
            builder.Append("<si>").Append(item).Append("</si>");
        }

        return builder.Append("</sst>").ToString();
    }

    private static string WorksheetXml(SheetSpec sheet, SheetPartIds ids)
    {
        var builder = new StringBuilder(XmlHeader);
        builder.Append(CultureInfo.InvariantCulture, $"<worksheet xmlns=\"{MainNamespace}\" xmlns:r=\"{RelationshipsNamespace}\">");
        builder.Append(sheet.ColumnsXml);
        builder.Append("<sheetData>");
        foreach (string row in sheet.Rows)
        {
            builder.Append(row);
        }

        builder.Append("</sheetData>");
        if (sheet.DataValidations.Count > 0)
        {
            builder.Append(CultureInfo.InvariantCulture, $"<dataValidations count=\"{sheet.DataValidations.Count}\">");
            sheet.DataValidations.ForEach(validation => builder.Append(validation));
            builder.Append("</dataValidations>");
        }

        if (sheet.Hyperlinks.Count > 0)
        {
            builder.Append("<hyperlinks>");
            for (int i = 0; i < sheet.Hyperlinks.Count; i++)
            {
                HyperlinkSpec link = sheet.Hyperlinks[i];
                builder.Append(CultureInfo.InvariantCulture, $"<hyperlink ref=\"{link.Reference}\"");
                if (ids.HyperlinkIds[i] is { } linkId)
                {
                    builder.Append(CultureInfo.InvariantCulture, $" r:id=\"{linkId}\"");
                }

                if (link.Location is not null)
                {
                    builder.Append(CultureInfo.InvariantCulture, $" location=\"{Escape(link.Location)}\"");
                }

                if (link.Tooltip is not null)
                {
                    builder.Append(CultureInfo.InvariantCulture, $" tooltip=\"{Escape(link.Tooltip)}\"");
                }

                if (link.Display is not null)
                {
                    builder.Append(CultureInfo.InvariantCulture, $" display=\"{Escape(link.Display)}\"");
                }

                builder.Append("/>");
            }

            builder.Append("</hyperlinks>");
        }

        if (sheet.HeaderFooterXml is not null)
        {
            builder.Append("<headerFooter differentOddEven=\"1\" differentFirst=\"1\">").Append(sheet.HeaderFooterXml).Append("</headerFooter>");
        }

        if (ids.DrawingId is { } drawingId)
        {
            builder.Append(CultureInfo.InvariantCulture, $"<drawing r:id=\"{drawingId}\"/>");
        }

        if (ids.TableIds.Count > 0)
        {
            builder.Append(CultureInfo.InvariantCulture, $"<tableParts count=\"{ids.TableIds.Count}\">");
            ids.TableIds.ForEach(tableId => builder.Append(CultureInfo.InvariantCulture, $"<tablePart r:id=\"{tableId}\"/>"));
            builder.Append("</tableParts>");
        }

        return builder.Append("</worksheet>").ToString();
    }

    // Creates the parts that hang off the sheet and returns the relationship ids the worksheet XML refers to.
    private static SheetPartIds AddSheetParts(WorksheetPart worksheetPart, SheetSpec sheet, PivotTableCacheDefinitionPart? cachePart)
    {
        var ids = new SheetPartIds();
        if (sheet.Notes.Count > 0)
        {
            Feed(worksheetPart.AddNewPart<WorksheetCommentsPart>(), NotesXml(sheet.Notes));
        }

        if (sheet.ThreadedComments.Count > 0)
        {
            Feed(worksheetPart.AddNewPart<WorksheetThreadedCommentsPart>(), ThreadedCommentsXml(sheet.ThreadedComments));
        }

        if (sheet.HasPivotTable && cachePart is not null)
        {
            PivotTablePart pivotTablePart = worksheetPart.AddNewPart<PivotTablePart>();
            pivotTablePart.AddPart(cachePart);
            Feed(pivotTablePart, PivotTableXml);
        }

        foreach (HyperlinkSpec link in sheet.Hyperlinks)
        {
            ids.HyperlinkIds.Add(link.Target is null ? null : worksheetPart.AddHyperlinkRelationship(new Uri(link.Target, UriKind.RelativeOrAbsolute), true).Id);
        }

        foreach (TableSpec table in sheet.Tables)
        {
            TableDefinitionPart tablePart = worksheetPart.AddNewPart<TableDefinitionPart>();
            Feed(tablePart, TableXml(table, ids.TableIds.Count + 1));
            ids.TableIds.Add(worksheetPart.GetIdOfPart(tablePart));
        }

        bool hasDrawing = sheet.DrawingParagraphs.Count > 0 || sheet.AlternateContentParagraph is not null || sheet.Chart is not null
            || sheet.AltTextShapes.Count > 0 || sheet.SmartArtParagraphs.Count > 0;
        if (!hasDrawing)
        {
            return ids;
        }

        DrawingsPart drawingsPart = worksheetPart.AddNewPart<DrawingsPart>();
        string? chartId = null;
        if (sheet.Chart is { } chart)
        {
            ChartPart chartPart = drawingsPart.AddNewPart<ChartPart>();
            Feed(chartPart, ChartXml(chart, AddUserShapes(chartPart, chart), AddEmbeddedWorkbook(chartPart, chart)));
            chartId = drawingsPart.GetIdOfPart(chartPart);
        }

        Feed(drawingsPart, DrawingXml(sheet, chartId, sheet.SmartArtParagraphs.Count > 0 ? AddSmartArt(drawingsPart, sheet.SmartArtParagraphs) : null));
        ids.DrawingId = worksheetPart.GetIdOfPart(drawingsPart);
        return ids;
    }

    private static string TableXml(TableSpec table, int id)
    {
        var builder = new StringBuilder(XmlHeader);
        builder.Append(CultureInfo.InvariantCulture, $"<table xmlns=\"{MainNamespace}\" id=\"{id}\" name=\"{Escape(table.Name)}\" displayName=\"{Escape(table.Name)}\" ref=\"{table.Reference}\" totalsRowShown=\"0\">");
        builder.Append(CultureInfo.InvariantCulture, $"<autoFilter ref=\"{table.Reference}\"/><tableColumns count=\"{table.Columns.Count}\">");
        for (int i = 0; i < table.Columns.Count; i++)
        {
            string? calculated = table.CalculatedFormulas?.GetValueOrDefault(table.Columns[i]);
            string inner = calculated is null ? string.Empty : $"<calculatedColumnFormula>{Escape(calculated)}</calculatedColumnFormula>";
            builder.Append(CultureInfo.InvariantCulture, $"<tableColumn id=\"{i + 1}\" name=\"{Escape(table.Columns[i])}\"{(calculated is null ? "/>" : $">{inner}</tableColumn>")}");
        }

        return builder.Append("</tableColumns><tableStyleInfo name=\"TableStyleMedium2\" showFirstColumn=\"0\" showLastColumn=\"0\" showRowStripes=\"1\" showColumnStripes=\"0\"/></table>").ToString();
    }

    // Adds a SmartArt graphic: the data part that holds the text, the three definition parts the frame needs, and the
    // drawing that older readers use (it repeats the text). Returns the relationship ids of the data, layout, style and colors parts.
    private static (string Data, string Layout, string Style, string Colors) AddSmartArt(DrawingsPart drawingsPart, List<string> paragraphs)
    {
        const string DiagramNamespace = "http://schemas.openxmlformats.org/drawingml/2006/diagram";
        const string DrawingNamespace = "http://schemas.openxmlformats.org/drawingml/2006/main";

        DiagramDataPart dataPart = drawingsPart.AddNewPart<DiagramDataPart>();
        var data = new StringBuilder(XmlHeader);
        data.Append(CultureInfo.InvariantCulture, $"<dgm:dataModel xmlns:dgm=\"{DiagramNamespace}\" xmlns:a=\"{DrawingNamespace}\"><dgm:ptLst>");
        data.Append("<dgm:pt modelId=\"0\" type=\"doc\"><dgm:prSet/><dgm:spPr/><dgm:t><a:bodyPr/><a:lstStyle/><a:p><a:endParaRPr lang=\"en-US\"/></a:p></dgm:t></dgm:pt>");
        for (int i = 0; i < paragraphs.Count; i++)
        {
            data.Append(CultureInfo.InvariantCulture, $"<dgm:pt modelId=\"{i + 1}\"><dgm:prSet/><dgm:spPr/><dgm:t><a:bodyPr/><a:lstStyle/><a:p><a:r><a:rPr lang=\"en-US\"/><a:t>{Escape(paragraphs[i])}</a:t></a:r></a:p></dgm:t></dgm:pt>");
        }

        data.Append("</dgm:ptLst><dgm:cxnLst/><dgm:bg/><dgm:whole/></dgm:dataModel>");
        Feed(dataPart, data.ToString());

        DiagramLayoutDefinitionPart layoutPart = drawingsPart.AddNewPart<DiagramLayoutDefinitionPart>();
        Feed(layoutPart, XmlHeader + $"<dgm:layoutDef xmlns:dgm=\"{DiagramNamespace}\" uniqueId=\"urn:test/layout\"><dgm:layoutNode name=\"root\"/></dgm:layoutDef>");
        DiagramStylePart stylePart = drawingsPart.AddNewPart<DiagramStylePart>();
        Feed(stylePart, XmlHeader + $"<dgm:styleDef xmlns:dgm=\"{DiagramNamespace}\" uniqueId=\"urn:test/style\"><dgm:styleLbl name=\"node0\"/></dgm:styleDef>");
        DiagramColorsPart colorsPart = drawingsPart.AddNewPart<DiagramColorsPart>();
        Feed(colorsPart, XmlHeader + $"<dgm:colorsDef xmlns:dgm=\"{DiagramNamespace}\" uniqueId=\"urn:test/colors\"><dgm:styleLbl name=\"node0\"/></dgm:colorsDef>");

        DiagramPersistLayoutPart persistPart = drawingsPart.AddNewPart<DiagramPersistLayoutPart>();
        var persist = new StringBuilder(XmlHeader);
        persist.Append(CultureInfo.InvariantCulture, $"<dsp:drawing xmlns:dgm=\"{DiagramNamespace}\" xmlns:dsp=\"http://schemas.microsoft.com/office/drawing/2008/diagram\" xmlns:a=\"{DrawingNamespace}\"><dsp:spTree><dsp:nvGrpSpPr><dsp:cNvPr id=\"0\" name=\"\"/><dsp:cNvGrpSpPr/></dsp:nvGrpSpPr><dsp:grpSpPr/>");
        for (int i = 0; i < paragraphs.Count; i++)
        {
            persist.Append(CultureInfo.InvariantCulture, $"<dsp:sp modelId=\"{i + 1}\"><dsp:nvSpPr><dsp:cNvPr id=\"0\" name=\"\"/><dsp:cNvSpPr/></dsp:nvSpPr><dsp:spPr/><dsp:txBody><a:bodyPr/><a:lstStyle/><a:p><a:r><a:rPr lang=\"en-US\"/><a:t>{Escape(paragraphs[i])}</a:t></a:r></a:p></dsp:txBody></dsp:sp>");
        }

        persist.Append("</dsp:spTree></dsp:drawing>");
        Feed(persistPart, persist.ToString());

        return (drawingsPart.GetIdOfPart(dataPart), drawingsPart.GetIdOfPart(layoutPart), drawingsPart.GetIdOfPart(stylePart), drawingsPart.GetIdOfPart(colorsPart));
    }

    private static string? AddEmbeddedWorkbook(ChartPart chartPart, ChartSpec chart)
    {
        if (!chart.EmbeddedWorkbook)
        {
            return null;
        }

        EmbeddedPackagePart embedded = chartPart.AddNewPart<EmbeddedPackagePart>("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", "rId90");
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes("fake embedded workbook with Nguyen Van A"));
        embedded.FeedData(stream);
        return chartPart.GetIdOfPart(embedded);
    }

    private static string NotesXml(List<(string Reference, string Text)> notes)
    {
        var builder = new StringBuilder(XmlHeader);
        builder.Append(CultureInfo.InvariantCulture, $"<comments xmlns=\"{MainNamespace}\"><authors><author>Test Author</author></authors><commentList>");
        foreach ((string reference, string text) in notes)
        {
            builder.Append(CultureInfo.InvariantCulture, $"<comment ref=\"{reference}\" authorId=\"0\"><text><r><t xml:space=\"preserve\">{Escape(text)}</t></r></text></comment>");
        }

        return builder.Append("</commentList></comments>").ToString();
    }

    private static string ThreadedCommentsXml(List<(string Reference, string Text)> comments)
    {
        const string personId = "{11111111-1111-1111-1111-111111111111}";
        var builder = new StringBuilder(XmlHeader);
        builder.Append("<ThreadedComments xmlns=\"http://schemas.microsoft.com/office/spreadsheetml/2018/threadedcomments\">");
        for (int i = 0; i < comments.Count; i++)
        {
            builder.Append(CultureInfo.InvariantCulture, $"<threadedComment ref=\"{comments[i].Reference}\" dT=\"2024-01-01T10:00:00.00\" personId=\"{personId}\" id=\"{{00000000-0000-0000-0000-{i + 1:D12}}}\"><text>{Escape(comments[i].Text)}</text></threadedComment>");
        }

        return builder.Append("</ThreadedComments>").ToString();
    }

    private const string PersonListXml =
        XmlHeader + "<personList xmlns=\"http://schemas.microsoft.com/office/spreadsheetml/2018/threadedcomments\"><person displayName=\"Test Author\" id=\"{11111111-1111-1111-1111-111111111111}\" userId=\"test.author\" providerId=\"None\"/></personList>";

    private static string DrawingXml(SheetSpec sheet, string? chartId, (string Data, string Layout, string Style, string Colors)? smartArt)
    {
        var builder = new StringBuilder(XmlHeader);
        builder.Append("<xdr:wsDr xmlns:xdr=\"http://schemas.openxmlformats.org/drawingml/2006/spreadsheetDrawing\" xmlns:a=\"http://schemas.openxmlformats.org/drawingml/2006/main\" ");
        builder.Append(CultureInfo.InvariantCulture, $"xmlns:r=\"{RelationshipsNamespace}\" xmlns:c=\"http://schemas.openxmlformats.org/drawingml/2006/chart\" ");
        builder.Append("xmlns:mc=\"http://schemas.openxmlformats.org/markup-compatibility/2006\" xmlns:a14=\"http://schemas.microsoft.com/office/drawing/2010/main\">");

        if (sheet.DrawingParagraphs.Count > 0)
        {
            builder.Append(Anchor(ShapeXml(2, "TextBox 1", sheet.DrawingParagraphs), column: 8));
        }

        if (sheet.AlternateContentParagraph is { } alternate)
        {
            string shape = Anchor(ShapeXml(3, "TextBox 2", [alternate], sheet.AlternateContentAltText), column: 12);
            builder.Append("<mc:AlternateContent><mc:Choice Requires=\"a14\">").Append(shape).Append("</mc:Choice><mc:Fallback>").Append(shape).Append("</mc:Fallback></mc:AlternateContent>");
        }

        for (int i = 0; i < sheet.AltTextShapes.Count; i++)
        {
            (string? description, string? title) = sheet.AltTextShapes[i];
            builder.Append(Anchor(ShapeXml(10 + i, $"Shape {i + 1}", [], description, title), column: 20 + (i * 4)));
        }

        if (smartArt is { } ids)
        {
            builder.Append(Anchor(
                $"<xdr:graphicFrame macro=\"\"><xdr:nvGraphicFramePr><xdr:cNvPr id=\"5\" name=\"Diagram 1\"/><xdr:cNvGraphicFramePr/></xdr:nvGraphicFramePr><xdr:xfrm><a:off x=\"0\" y=\"0\"/><a:ext cx=\"0\" cy=\"0\"/></xdr:xfrm><a:graphic><a:graphicData uri=\"http://schemas.openxmlformats.org/drawingml/2006/diagram\"><dgm:relIds xmlns:dgm=\"http://schemas.openxmlformats.org/drawingml/2006/diagram\" r:dm=\"{ids.Data}\" r:lo=\"{ids.Layout}\" r:qs=\"{ids.Style}\" r:cs=\"{ids.Colors}\"/></a:graphicData></a:graphic></xdr:graphicFrame>",
                column: 40));
        }

        if (chartId is not null)
        {
            builder.Append(Anchor(
                $"<xdr:graphicFrame macro=\"\"><xdr:nvGraphicFramePr><xdr:cNvPr id=\"4\" name=\"Chart 1\"/><xdr:cNvGraphicFramePr/></xdr:nvGraphicFramePr><xdr:xfrm><a:off x=\"0\" y=\"0\"/><a:ext cx=\"0\" cy=\"0\"/></xdr:xfrm><a:graphic><a:graphicData uri=\"http://schemas.openxmlformats.org/drawingml/2006/chart\"><c:chart r:id=\"{chartId}\"/></a:graphicData></a:graphic></xdr:graphicFrame>",
                column: 16));
        }

        return builder.Append("</xdr:wsDr>").ToString();
    }

    private static string Anchor(string content, int column) =>
        $"<xdr:twoCellAnchor><xdr:from><xdr:col>{column}</xdr:col><xdr:colOff>0</xdr:colOff><xdr:row>1</xdr:row><xdr:rowOff>0</xdr:rowOff></xdr:from><xdr:to><xdr:col>{column + 3}</xdr:col><xdr:colOff>0</xdr:colOff><xdr:row>6</xdr:row><xdr:rowOff>0</xdr:rowOff></xdr:to>{content}<xdr:clientData/></xdr:twoCellAnchor>";

    private static string ShapeXml(int id, string name, List<string> paragraphs, string? description = null, string? title = null)
    {
        var builder = new StringBuilder();
        builder.Append(CultureInfo.InvariantCulture, $"<xdr:sp macro=\"\" textlink=\"\"><xdr:nvSpPr><xdr:cNvPr id=\"{id}\" name=\"{name}\"{(description is null ? string.Empty : $" descr=\"{Escape(description)}\"")}{(title is null ? string.Empty : $" title=\"{Escape(title)}\"")}/><xdr:cNvSpPr txBox=\"1\"/></xdr:nvSpPr>");
        builder.Append("<xdr:spPr><a:xfrm><a:off x=\"0\" y=\"0\"/><a:ext cx=\"100\" cy=\"100\"/></a:xfrm><a:prstGeom prst=\"rect\"><a:avLst/></a:prstGeom></xdr:spPr>");
        builder.Append("<xdr:txBody><a:bodyPr/><a:lstStyle/>");
        if (paragraphs.Count == 0)
        {
            builder.Append("<a:p/>");
        }

        foreach (string paragraph in paragraphs)
        {
            // "||" splits a paragraph into runs separated by a line break (the break adds no character).
            string runs = string.Join("<a:br/>", paragraph.Split("||").Select(run => $"<a:r><a:rPr lang=\"en-US\"/><a:t>{Escape(run)}</a:t></a:r>"));
            builder.Append(CultureInfo.InvariantCulture, $"<a:p>{runs}</a:p>");
        }

        return builder.Append("</xdr:txBody></xdr:sp>").ToString();
    }

    // Adds the text box drawn inside the chart (if any) and returns its relationship id.
    private static string? AddUserShapes(ChartPart chartPart, ChartSpec chart)
    {
        if (chart.UserShapeText is null)
        {
            return null;
        }

        ChartDrawingPart userShapes = chartPart.AddNewPart<ChartDrawingPart>();
        Feed(
            userShapes,
            XmlHeader
            + "<c:userShapes xmlns:c=\"http://schemas.openxmlformats.org/drawingml/2006/chart\" xmlns:cdr=\"http://schemas.openxmlformats.org/drawingml/2006/chartDrawing\" xmlns:a=\"http://schemas.openxmlformats.org/drawingml/2006/main\">"
            + "<cdr:relSizeAnchor><cdr:from><cdr:x>0</cdr:x><cdr:y>0</cdr:y></cdr:from><cdr:to><cdr:x>0.5</cdr:x><cdr:y>0.5</cdr:y></cdr:to>"
            + "<cdr:sp macro=\"\" textlink=\"\"><cdr:nvSpPr><cdr:cNvPr id=\"2\" name=\"TextBox 1\"/><cdr:cNvSpPr txBox=\"1\"/></cdr:nvSpPr>"
            + "<cdr:spPr><a:xfrm><a:off x=\"0\" y=\"0\"/><a:ext cx=\"100\" cy=\"100\"/></a:xfrm><a:prstGeom prst=\"rect\"><a:avLst/></a:prstGeom></cdr:spPr>"
            + "<cdr:txBody><a:bodyPr/><a:lstStyle/><a:p><a:r><a:rPr lang=\"en-US\"/><a:t>" + Escape(chart.UserShapeText) + "</a:t></a:r></a:p></cdr:txBody></cdr:sp></cdr:relSizeAnchor></c:userShapes>");
        return chartPart.GetIdOfPart(userShapes);
    }

    private static string ChartXml(ChartSpec chart, string? userShapesId, string? externalDataId = null)
    {
        string Title(string text) =>
            $"<c:title><c:tx><c:rich><a:bodyPr/><a:lstStyle/><a:p><a:r><a:rPr lang=\"en-US\"/><a:t>{Escape(text)}</a:t></a:r></a:p></c:rich></c:tx><c:overlay val=\"0\"/></c:title>";

        return XmlHeader
            + "<c:chartSpace xmlns:c=\"http://schemas.openxmlformats.org/drawingml/2006/chart\" xmlns:a=\"http://schemas.openxmlformats.org/drawingml/2006/main\" xmlns:r=\"" + RelationshipsNamespace + "\">"
            + "<c:chart>" + Title(chart.Title) + "<c:autoTitleDeleted val=\"0\"/><c:plotArea><c:layout/>"
            + "<c:barChart><c:barDir val=\"col\"/><c:grouping val=\"clustered\"/><c:varyColors val=\"0\"/><c:ser><c:idx val=\"0\"/><c:order val=\"0\"/>"
            + "<c:tx><c:strRef><c:f>Pivot!$B$3</c:f><c:strCache><c:ptCount val=\"1\"/><c:pt idx=\"0\"><c:v>Sum of Amount</c:v></c:pt></c:strCache></c:strRef></c:tx>"
            + "<c:cat><c:strRef><c:f>Pivot!$A$4:$A$5</c:f><c:strCache><c:ptCount val=\"2\"/><c:pt idx=\"0\"><c:v>Nguyen Van A</c:v></c:pt><c:pt idx=\"1\"><c:v>Tran Thi B</c:v></c:pt></c:strCache></c:strRef></c:cat>"
            + "<c:val><c:numRef><c:f>Pivot!$B$4:$B$5</c:f><c:numCache><c:formatCode>General</c:formatCode><c:ptCount val=\"2\"/><c:pt idx=\"0\"><c:v>10</c:v></c:pt><c:pt idx=\"1\"><c:v>20</c:v></c:pt></c:numCache></c:numRef></c:val>"
            + "</c:ser><c:axId val=\"1\"/><c:axId val=\"2\"/></c:barChart>"
            + "<c:catAx><c:axId val=\"1\"/><c:scaling><c:orientation val=\"minMax\"/></c:scaling><c:delete val=\"0\"/><c:axPos val=\"b\"/>" + Title(chart.AxisTitle) + "<c:crossAx val=\"2\"/></c:catAx>"
            + "<c:valAx><c:axId val=\"2\"/><c:scaling><c:orientation val=\"minMax\"/></c:scaling><c:delete val=\"0\"/><c:axPos val=\"l\"/><c:crossAx val=\"1\"/></c:valAx>"
            + "</c:plotArea><c:plotVisOnly val=\"1\"/></c:chart>"
            + (externalDataId is null ? string.Empty : $"<c:externalData r:id=\"{externalDataId}\"><c:autoUpdate val=\"0\"/></c:externalData>")
            + (userShapesId is null ? string.Empty : $"<c:userShapes r:id=\"{userShapesId}\"/>")
            + "</c:chartSpace>";
    }

    private static string PivotCacheDefinitionXml(string recordsId, bool fieldGroups) =>
        XmlHeader
        + $"<pivotCacheDefinition xmlns=\"{MainNamespace}\" xmlns:r=\"{RelationshipsNamespace}\" r:id=\"{recordsId}\" refreshedBy=\"Test Author\" refreshedDate=\"45000\" createdVersion=\"6\" refreshedVersion=\"6\" minRefreshableVersion=\"3\" recordCount=\"2\">"
        + $"<cacheSource type=\"worksheet\"><worksheetSource ref=\"A3:B5\" sheet=\"Pivot\"/></cacheSource><cacheFields count=\"{(fieldGroups ? 4 : 2)}\">"
        + "<cacheField name=\"Row Labels\" numFmtId=\"0\"><sharedItems count=\"2\"><s v=\"Nguyen Van A\"/><s v=\"Tran Thi B\"/></sharedItems></cacheField>"
        + "<cacheField name=\"Sum of Amount\" numFmtId=\"0\"><sharedItems containsSemiMixedTypes=\"0\" containsString=\"0\" containsNumber=\"1\" containsInteger=\"1\" minValue=\"10\" maxValue=\"20\"/></cacheField>"
        + (fieldGroups ? PivotFieldGroupsXml : string.Empty)
        + "</cacheFields></pivotCacheDefinition>";

    private const string PivotFieldGroupsXml =
        "<cacheField name=\"Group A\" numFmtId=\"0\"><sharedItems count=\"2\"><s v=\"Nguyen Van A\"/><s v=\"Tran Thi B\"/></sharedItems><fieldGroup base=\"0\"><discretePr count=\"2\"><x v=\"0\"/><x v=\"1\"/></discretePr><groupItems count=\"3\"><s v=\"Group Secret One\"/><s v=\"Group Secret Two\"/><s v=\"Other\"/></groupItems></fieldGroup></cacheField>"
        + "<cacheField name=\"Amount range\" numFmtId=\"0\"><sharedItems containsSemiMixedTypes=\"0\" containsString=\"0\" containsNumber=\"1\" containsInteger=\"1\" minValue=\"10\" maxValue=\"20\"/><fieldGroup base=\"1\"><rangePr autoStart=\"0\" autoEnd=\"0\" startNum=\"123456\" endNum=\"987654\" groupInterval=\"10\"/><groupItems count=\"3\"><s v=\"&lt;123456\"/><s v=\"123456-987654\"/><s v=\"&gt;987654\"/></groupItems></fieldGroup></cacheField>";

    private const string PivotCacheRecordsXml =
        XmlHeader + "<pivotCacheRecords xmlns=\"" + MainNamespace + "\" count=\"2\"><r><x v=\"0\"/><n v=\"10\"/></r><r><x v=\"1\"/><n v=\"20\"/></r></pivotCacheRecords>";

    private const string PivotTableXml =
        XmlHeader + "<pivotTableDefinition xmlns=\"" + MainNamespace + "\" name=\"PivotTable1\" cacheId=\"1\" applyNumberFormats=\"0\" applyBorderFormats=\"0\" applyFontFormats=\"0\" applyPatternFormats=\"0\" applyAlignmentFormats=\"0\" applyWidthHeightFormats=\"1\" dataCaption=\"Values\" updatedVersion=\"6\" minRefreshableVersion=\"3\" useAutoFormatting=\"1\" itemPrintTitles=\"1\" createdVersion=\"6\" indent=\"0\" outline=\"1\" outlineData=\"1\" multipleFieldFilters=\"0\">"
        + "<location ref=\"D3:E6\" firstHeaderRow=\"1\" firstDataRow=\"1\" firstDataCol=\"1\"/>"
        + "<pivotFields count=\"2\"><pivotField axis=\"axisRow\" showAll=\"0\"><items count=\"3\"><item x=\"0\"/><item x=\"1\"/><item t=\"default\"/></items></pivotField><pivotField dataField=\"1\" showAll=\"0\"/></pivotFields>"
        + "<rowFields count=\"1\"><field x=\"0\"/></rowFields><rowItems count=\"3\"><i><x/></i><i><x v=\"1\"/></i><i t=\"grand\"><x/></i></rowItems><colItems count=\"1\"><i/></colItems>"
        + "<dataFields count=\"1\"><dataField name=\"Sum of Amount\" fld=\"1\" baseField=\"0\" baseItem=\"0\"/></dataFields></pivotTableDefinition>";

    private const string StylesXml =
        XmlHeader + "<styleSheet xmlns=\"" + MainNamespace + "\">"
        + "<numFmts count=\"5\"><numFmt numFmtId=\"164\" formatCode=\"dd/mm/yyyy\"/><numFmt numFmtId=\"165\" formatCode=\"#,##0\\ &quot;d&quot;\"/><numFmt numFmtId=\"166\" formatCode=\"[$-409]d\\-mmm\\-yy\"/><numFmt numFmtId=\"167\" formatCode=\"0.00E+00\"/><numFmt numFmtId=\"168\" formatCode=\"[h]:mm:ss\"/></numFmts>"
        + "<fonts count=\"2\"><font><sz val=\"11\"/><name val=\"Calibri\"/></font><font><b/><sz val=\"11\"/><name val=\"Calibri\"/></font></fonts>"
        + "<fills count=\"2\"><fill><patternFill patternType=\"none\"/></fill><fill><patternFill patternType=\"gray125\"/></fill></fills>"
        + "<borders count=\"1\"><border><left/><right/><top/><bottom/><diagonal/></border></borders>"
        + "<cellStyleXfs count=\"1\"><xf numFmtId=\"0\" fontId=\"0\" fillId=\"0\" borderId=\"0\"/></cellStyleXfs>"
        + "<cellXfs count=\"8\"><xf numFmtId=\"0\" fontId=\"0\" fillId=\"0\" borderId=\"0\" xfId=\"0\"/><xf numFmtId=\"14\" fontId=\"0\" fillId=\"0\" borderId=\"0\" xfId=\"0\" applyNumberFormat=\"1\"/>"
        + "<xf numFmtId=\"164\" fontId=\"0\" fillId=\"0\" borderId=\"0\" xfId=\"0\" applyNumberFormat=\"1\"/><xf numFmtId=\"0\" fontId=\"1\" fillId=\"0\" borderId=\"0\" xfId=\"0\" applyFont=\"1\"/>"
        + "<xf numFmtId=\"165\" fontId=\"0\" fillId=\"0\" borderId=\"0\" xfId=\"0\" applyNumberFormat=\"1\"/><xf numFmtId=\"166\" fontId=\"0\" fillId=\"0\" borderId=\"0\" xfId=\"0\" applyNumberFormat=\"1\"/>"
        + "<xf numFmtId=\"167\" fontId=\"0\" fillId=\"0\" borderId=\"0\" xfId=\"0\" applyNumberFormat=\"1\"/><xf numFmtId=\"168\" fontId=\"0\" fillId=\"0\" borderId=\"0\" xfId=\"0\" applyNumberFormat=\"1\"/></cellXfs>"
        + "<cellStyles count=\"1\"><cellStyle name=\"Normal\" xfId=\"0\" builtinId=\"0\"/></cellStyles></styleSheet>";

    /// <summary>One sheet of the generated workbook.</summary>
    internal sealed class SheetSpec
    {
        internal SheetSpec(string name, string? state)
        {
            Name = name;
            State = state;
        }

        /// <summary>Sheet name.</summary>
        public string Name { get; }

        /// <summary>Null, <c>hidden</c> or <c>veryHidden</c>.</summary>
        public string? State { get; }

        /// <summary>Optional <c>cols</c> element.</summary>
        public string? ColumnsXml { get; set; }

        /// <summary>Row elements.</summary>
        public List<string> Rows { get; } = [];

        /// <summary>Full <c>dataValidation</c> elements.</summary>
        public List<string> DataValidations { get; } = [];

        /// <summary>Children of <c>headerFooter</c>, or null for none.</summary>
        public string? HeaderFooterXml { get; set; }

        /// <summary>Notes (legacy comments) as cell reference and text.</summary>
        public List<(string Reference, string Text)> Notes { get; } = [];

        /// <summary>Threaded comments as cell reference and text.</summary>
        public List<(string Reference, string Text)> ThreadedComments { get; } = [];

        /// <summary>Paragraphs of one text box shape.</summary>
        public List<string> DrawingParagraphs { get; } = [];

        /// <summary>Text of a shape wrapped in markup compatibility Choice and Fallback (the same shape in both).</summary>
        public string? AlternateContentParagraph { get; set; }

        /// <summary>A chart with a title and an axis title, or null.</summary>
        public ChartSpec? Chart { get; set; }

        /// <summary>Hyperlinks of the sheet.</summary>
        public List<HyperlinkSpec> Hyperlinks { get; } = [];

        /// <summary>Extra empty shapes that only carry alt text (description and title).</summary>
        public List<(string? Description, string? Title)> AltTextShapes { get; } = [];

        /// <summary>Alt text of the shape wrapped in markup compatibility Choice and Fallback (set with <see cref="AlternateContentParagraph"/>).</summary>
        public string? AlternateContentAltText { get; set; }

        /// <summary>Paragraphs of a SmartArt graphic of the sheet.</summary>
        public List<string> SmartArtParagraphs { get; } = [];

        /// <summary>Excel tables of the sheet.</summary>
        public List<TableSpec> Tables { get; } = [];

        /// <summary>Adds a pivot table (with its cache) to this sheet; the cache reads the sheet named <c>Pivot</c>.</summary>
        public bool HasPivotTable { get; set; }

        /// <summary>Set for a chart sheet: the chart it holds (it has no cells).</summary>
        public ChartSpec? ChartSheetChart { get; set; }

        /// <summary>When set, replaces the whole worksheet XML (to test damaged content).</summary>
        public string? RawXml { get; set; }

        /// <summary>Adds a row.</summary>
        public void AddRow(int rowNumber, params string[] cells) =>
            Rows.Add($"<row r=\"{rowNumber}\">{string.Concat(cells)}</row>");

        /// <summary>Adds a hidden row.</summary>
        public void AddHiddenRow(int rowNumber, params string[] cells) =>
            Rows.Add($"<row r=\"{rowNumber}\" hidden=\"1\">{string.Concat(cells)}</row>");
    }

    /// <summary>A hyperlink: an external target or an internal location, with optional tooltip and display text.</summary>
    internal sealed record HyperlinkSpec(string Reference, string? Target = null, string? Location = null, string? Tooltip = null, string? Display = null);

    /// <summary>An Excel table over a range whose first row holds the column names.</summary>
    internal sealed record TableSpec(string Name, string Reference, List<string> Columns, Dictionary<string, string>? CalculatedFormulas = null);

    /// <summary>The relationship ids the worksheet XML refers to.</summary>
    internal sealed class SheetPartIds
    {
        public string? DrawingId { get; set; }

        public List<string?> HyperlinkIds { get; } = [];

        public List<string> TableIds { get; } = [];
    }

    /// <summary>Texts of the chart that the builder generates.</summary>
    /// <param name="Title">Chart title.</param>
    /// <param name="AxisTitle">Title of the category axis.</param>
    /// <param name="UserShapeText">Text of a text box drawn inside the chart, or null for none.</param>
    /// <param name="EmbeddedWorkbook">True to give the chart an embedded workbook part (a copy of its data).</param>
    internal sealed record ChartSpec(string Title, string AxisTitle, string? UserShapeText = null, bool EmbeddedWorkbook = false);
}
