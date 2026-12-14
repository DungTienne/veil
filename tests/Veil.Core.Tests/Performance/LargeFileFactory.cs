using System.Globalization;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Spreadsheet;
using Veil.Core.Tests.Documents.Docx;
using Veil.Core.Tests.Documents.Xlsx;

namespace Veil.Core.Tests.Performance;

/// <summary>A generated file and what is known about it.</summary>
/// <param name="Path">The full path.</param>
/// <param name="TextCells">How many text cells (xlsx, xls) or paragraphs (docx) hold text.</param>
/// <param name="SensitiveTexts">How many of them hold a made-up phone, email or citizen id.</param>
public sealed record LargeFile(string Path, int TextCells, int SensitiveTexts)
{
    /// <summary>Gets the size of the file in megabytes.</summary>
    public double SizeMb => new FileInfo(Path).Length / (1024d * 1024d);
}

/// <summary>
/// Makes the large files of the performance tests in a folder that the caller deletes. Everything in them is fake. The
/// workbook is written with the SAX writer of the Open XML SDK, so making it takes seconds and little memory.
/// </summary>
public static class LargeFileFactory
{
    /// <summary>Sheets of the large workbook (the target of the requirements).</summary>
    public const int Sheets = 30;

    /// <summary>Rows of every sheet of the large workbook, the header row included.</summary>
    public const int RowsPerSheet = 30_000;

    /// <summary>Paragraphs of the body of the large document, tables not counted.</summary>
    public const int Paragraphs = 150_000;

    /// <summary>The most rows of an .xls sheet.</summary>
    public const int XlsRows = 65_536;

    /// <summary>
    /// Makes a workbook of <see cref="Sheets"/> sheets with <see cref="RowsPerSheet"/> rows: a header and one text in column A
    /// on every row (about one in ten is a phone, an email or a citizen id), a note in column B on every tenth row, and a formula
    /// with a phone in a string literal in column C on every hundredth row. About 1,000,000 cells. Texts come from a shared string table
    /// in which the filler texts are reused.
    /// </summary>
    /// <param name="folder">Where the file is made.</param>
    /// <param name="sheets">The number of sheets.</param>
    /// <param name="rowsPerSheet">The rows of every sheet.</param>
    public static LargeFile CreateWorkbook(string folder, int sheets = Sheets, int rowsPerSheet = RowsPerSheet)
    {
        string path = System.IO.Path.Combine(folder, "large.xlsx");
        var strings = new Dictionary<string, int>(StringComparer.Ordinal);
        int textCells = 0;
        int sensitive = 0;

        int Intern(string text)
        {
            if (!strings.TryGetValue(text, out int index))
            {
                index = strings.Count;
                strings.Add(text, index);
            }

            return index;
        }

        using (var document = SpreadsheetDocument.Create(path, SpreadsheetDocumentType.Workbook))
        {
            WorkbookPart workbook = document.AddWorkbookPart();
            workbook.Workbook = new Workbook();
            var sheetList = new Sheets();
            for (int s = 0; s < sheets; s++)
            {
                WorksheetPart part = workbook.AddNewPart<WorksheetPart>();
                using (OpenXmlWriter writer = OpenXmlWriter.Create(part))
                {
                    writer.WriteStartElement(new Worksheet());
                    writer.WriteStartElement(new SheetData());
                    for (int r = 1; r <= rowsPerSheet; r++)
                    {
                        writer.WriteStartElement(new Row { RowIndex = (uint)r });
                        long n = ((long)s * rowsPerSheet) + r;
                        string a;
                        if (r == 1)
                        {
                            a = "Thông tin liên hệ";
                        }
                        else if (n % 10 == 3)
                        {
                            a = FakeData.Sensitive(n / 10);
                            sensitive++;
                        }
                        else
                        {
                            a = FakeData.Filler(n);
                        }

                        WriteText(writer, "A", r, Intern(a));
                        textCells++;
                        if (r == 1)
                        {
                            WriteText(writer, "B", r, Intern("Ghi chú"));
                            textCells++;
                        }
                        else if (r % 10 == 0)
                        {
                            bool secret = (r / 10) % 3 == 0;
                            WriteText(writer, "B", r, Intern(secret ? FakeData.Sensitive((n / 10) + 1) : $"Đã liên hệ lần {r % 7}"));
                            textCells++;
                            if (secret)
                            {
                                sensitive++;
                            }
                        }

                        if (r > 1 && r % 100 == 0)
                        {
                            string phone = FakeData.Phone(n);
                            writer.WriteElement(new Cell
                            {
                                CellReference = string.Create(CultureInfo.InvariantCulture, $"C{r}"),
                                DataType = CellValues.String,
                                CellFormula = new CellFormula($"CONCATENATE(\"Liên hệ: \",\"{phone}\")"),
                                CellValue = new CellValue($"Liên hệ: {phone}"),
                            });
                            textCells++;
                            sensitive++;
                        }

                        writer.WriteEndElement();
                    }

                    writer.WriteEndElement();
                    writer.WriteEndElement();
                }

                sheetList.Append(new Sheet
                {
                    Name = string.Create(CultureInfo.InvariantCulture, $"Sheet{s + 1}"),
                    SheetId = (uint)(s + 1),
                    Id = workbook.GetIdOfPart(part),
                });
            }

            workbook.Workbook.Append(sheetList);
            workbook.Workbook.Save();

            // The shared string table is written last, when every text has its number.
            SharedStringTablePart tablePart = workbook.AddNewPart<SharedStringTablePart>();
            using (OpenXmlWriter writer = OpenXmlWriter.Create(tablePart))
            {
                writer.WriteStartElement(new SharedStringTable { Count = (uint)textCells, UniqueCount = (uint)strings.Count });
                foreach (string text in strings.Keys)
                {
                    writer.WriteElement(new SharedStringItem(new Text(text) { Space = SpaceProcessingModeValues.Preserve }));
                }

                writer.WriteEndElement();
            }

            WorkbookStylesPart styles = workbook.AddNewPart<WorkbookStylesPart>();
            styles.Stylesheet = new Stylesheet(
                new Fonts(new Font()) { Count = 1 },
                new Fills(new Fill(new PatternFill { PatternType = PatternValues.None }), new Fill(new PatternFill { PatternType = PatternValues.Gray125 })) { Count = 2 },
                new Borders(new Border()) { Count = 1 },
                new CellStyleFormats(new CellFormat()) { Count = 1 },
                new CellFormats(new CellFormat()) { Count = 1 });
            styles.Stylesheet.Save();
        }

        return new LargeFile(path, textCells, sensitive);
    }

    /// <summary>
    /// Makes a document of <see cref="Paragraphs"/> paragraphs, about one in ten with a phone, an email or a citizen id,
    /// and a small table (5 rows of 3 cells, some with a value) after every thousandth paragraph.
    /// </summary>
    /// <param name="folder">Where the file is made.</param>
    /// <param name="paragraphs">The number of paragraphs.</param>
    public static LargeFile CreateDocument(string folder, int paragraphs = Paragraphs)
    {
        var builder = new DocxTestFileBuilder();
        var blocks = new List<string>(paragraphs + (paragraphs / 1000));
        int texts = 0;
        int sensitive = 0;
        for (int i = 1; i <= paragraphs; i++)
        {
            if (i % 10 == 3)
            {
                blocks.Add(DocxTestFileBuilder.ParaText(FakeData.Sensitive(i / 10)));
                sensitive++;
            }
            else
            {
                blocks.Add(DocxTestFileBuilder.ParaText($"{FakeData.Filler(i)}, mục {i % 90}."));
            }

            texts++;
            if (i % 1000 == 0)
            {
                var rows = new string[5];
                for (int row = 0; row < rows.Length; row++)
                {
                    string[] cells = new string[3];
                    for (int cell = 0; cell < cells.Length; cell++)
                    {
                        long n = ((long)i * 15) + (row * 3) + cell;
                        bool secret = cell == 2;
                        cells[cell] = secret ? FakeData.Sensitive(n) : FakeData.Filler(n);
                        texts++;
                        if (secret)
                        {
                            sensitive++;
                        }
                    }

                    rows[row] = DocxTestFileBuilder.TextRow(cells);
                }

                blocks.Add(DocxTestFileBuilder.Table(rows));
            }
        }

        builder.Add([.. blocks]);
        string path = builder.Save(System.IO.Path.Combine(folder, "large.docx"));
        return new LargeFile(path, texts, sensitive);
    }

    /// <summary>
    /// Makes a workbook of one sheet of <see cref="XlsRows"/> rows and 4 text columns in the old binary format (BIFF8), written by
    /// <see cref="LargeXlsWriter"/>: no program that can write .xls is needed. Column A holds a sensitive value on one row in ten.
    /// </summary>
    /// <param name="folder">Where the file is made.</param>
    /// <param name="rows">The number of rows (at most <see cref="XlsRows"/>).</param>
    public static LargeFile CreateLegacyWorkbook(string folder, int rows = XlsRows)
    {
        string path = System.IO.Path.Combine(folder, "large.xls");
        (int texts, int sensitive) = LargeXlsWriter.Write(path, rows);
        return new LargeFile(path, texts, sensitive);
    }

    private static void WriteText(OpenXmlWriter writer, string column, int row, int sharedStringIndex) =>
        writer.WriteElement(new Cell
        {
            CellReference = string.Create(CultureInfo.InvariantCulture, $"{column}{row}"),
            DataType = CellValues.SharedString,
            CellValue = new CellValue(sharedStringIndex.ToString(CultureInfo.InvariantCulture)),
        });
}
