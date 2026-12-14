using System.IO.Compression;
using System.Text;
using System.Xml.Linq;

namespace Veil.App.Tests.ViewModels.CleanFiles;

/// <summary>Writes a tiny .xlsx file of fake data, so the real workbook scan (sheet by sheet) can be tested without a committed binary.</summary>
internal static class MiniWorkbook
{
    private static readonly XNamespace _main = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
    private static readonly XNamespace _relationships = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    private static readonly XNamespace _packageRelationships = "http://schemas.openxmlformats.org/package/2006/relationships";

    /// <summary>Creates a workbook; every sheet has one text cell per text.</summary>
    /// <param name="path">Where to write the file.</param>
    /// <param name="sheets">The sheets: name and the texts of column A.</param>
    public static void Create(string path, params (string Name, string[] Texts)[] sheets)
    {
        var strings = new List<string>();
        using FileStream stream = File.Create(path);
        using var archive = new ZipArchive(stream, ZipArchiveMode.Create);

        Write(archive, "[Content_Types].xml", ContentTypes(sheets.Length));
        Write(archive, "_rels/.rels", RootRelationships());
        Write(archive, "xl/workbook.xml", Workbook(sheets));
        Write(archive, "xl/_rels/workbook.xml.rels", WorkbookRelationships(sheets.Length));
        for (int s = 0; s < sheets.Length; s++)
        {
            Write(archive, $"xl/worksheets/sheet{s + 1}.xml", Sheet(sheets[s].Texts, strings));
        }

        Write(archive, "xl/sharedStrings.xml", new XDocument(new XElement(
            _main + "sst",
            strings.Select(text => new XElement(_main + "si", new XElement(_main + "t", text))))));
    }

    private static void Write(ZipArchive archive, string name, XDocument document)
    {
        ZipArchiveEntry entry = archive.CreateEntry(name);
        using Stream output = entry.Open();
        document.Save(output);
    }

    private static XDocument ContentTypes(int sheetCount)
    {
        XNamespace ns = "http://schemas.openxmlformats.org/package/2006/content-types";
        var root = new XElement(
            ns + "Types",
            new XElement(ns + "Default", new XAttribute("Extension", "rels"), new XAttribute("ContentType", "application/vnd.openxmlformats-package.relationships+xml")),
            new XElement(ns + "Default", new XAttribute("Extension", "xml"), new XAttribute("ContentType", "application/xml")),
            new XElement(ns + "Override", new XAttribute("PartName", "/xl/workbook.xml"), new XAttribute("ContentType", "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml")),
            new XElement(ns + "Override", new XAttribute("PartName", "/xl/sharedStrings.xml"), new XAttribute("ContentType", "application/vnd.openxmlformats-officedocument.spreadsheetml.sharedStrings+xml")));
        for (int s = 1; s <= sheetCount; s++)
        {
            root.Add(new XElement(ns + "Override", new XAttribute("PartName", $"/xl/worksheets/sheet{s}.xml"), new XAttribute("ContentType", "application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml")));
        }

        return new XDocument(root);
    }

    private static XDocument RootRelationships() => new(new XElement(
        _packageRelationships + "Relationships",
        new XElement(
            _packageRelationships + "Relationship",
            new XAttribute("Id", "rId1"),
            new XAttribute("Type", "http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument"),
            new XAttribute("Target", "xl/workbook.xml"))));

    private static XDocument Workbook((string Name, string[] Texts)[] sheets) => new(new XElement(
        _main + "workbook",
        new XAttribute(XNamespace.Xmlns + "r", _relationships),
        new XElement(
            _main + "sheets",
            sheets.Select((sheet, index) => new XElement(
                _main + "sheet",
                new XAttribute("name", sheet.Name),
                new XAttribute("sheetId", index + 1),
                new XAttribute(_relationships + "id", $"rId{index + 1}"))))));

    private static XDocument WorkbookRelationships(int sheetCount)
    {
        var root = new XElement(_packageRelationships + "Relationships");
        for (int s = 1; s <= sheetCount; s++)
        {
            root.Add(new XElement(
                _packageRelationships + "Relationship",
                new XAttribute("Id", $"rId{s}"),
                new XAttribute("Type", "http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet"),
                new XAttribute("Target", $"worksheets/sheet{s}.xml")));
        }

        root.Add(new XElement(
            _packageRelationships + "Relationship",
            new XAttribute("Id", "rIdStrings"),
            new XAttribute("Type", "http://schemas.openxmlformats.org/officeDocument/2006/relationships/sharedStrings"),
            new XAttribute("Target", "sharedStrings.xml")));
        return new XDocument(root);
    }

    private static XDocument Sheet(string[] texts, List<string> strings)
    {
        var data = new XElement(_main + "sheetData");
        for (int row = 0; row < texts.Length; row++)
        {
            strings.Add(texts[row]);
            data.Add(new XElement(
                _main + "row",
                new XAttribute("r", row + 1),
                new XElement(
                    _main + "c",
                    new XAttribute("r", $"A{row + 1}"),
                    new XAttribute("t", "s"),
                    new XElement(_main + "v", (strings.Count - 1).ToString(System.Globalization.CultureInfo.InvariantCulture)))));
        }

        return new XDocument(new XElement(_main + "worksheet", data));
    }
}
