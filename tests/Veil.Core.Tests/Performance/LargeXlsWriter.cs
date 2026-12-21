using System.Text;
using Veil.Core.Tests.Documents.Xlsx;

namespace Veil.Core.Tests.Performance;

/// <summary>
/// Writes a plain .xls (BIFF8 in a compound file) with one sheet of text cells, with no program that makes .xls. Only what a
/// reader needs is written: the workbook globals (fonts, styles, the sheet list, the shared strings) and one sheet of
/// <c>ROW</c> and <c>LABELSST</c> records. Every text is in the shared string table, as Excel writes it. All data is fake.
/// </summary>
internal static class LargeXlsWriter
{
    private const ushort Bof = 0x0809;
    private const ushort Eof = 0x000A;
    private const ushort CodePage = 0x0042;
    private const ushort Font = 0x0031;
    private const ushort Xf = 0x00E0;
    private const ushort BoundSheet = 0x0085;
    private const ushort Sst = 0x00FC;
    private const ushort Continue = 0x003C;
    private const ushort Dimensions = 0x0200;
    private const ushort Row = 0x0208;
    private const ushort LabelSst = 0x00FD;

    private const int Columns = 4;
    private const int RowsPerBlock = 32;
    private const int MaxRecordBody = 8224;
    private const ushort CellXf = 15;

    /// <summary>Writes the file.</summary>
    /// <param name="path">Where the file goes.</param>
    /// <param name="rows">The number of rows (at most 65,536).</param>
    /// <returns>The number of text cells and how many of them hold a sensitive value.</returns>
    public static (int TextCells, int Sensitive) Write(string path, int rows)
    {
        ArgumentOutOfRangeException.ThrowIfGreaterThan(rows, LargeFileFactory.XlsRows);

        var indexes = new Dictionary<string, int>(StringComparer.Ordinal);
        var unique = new List<string>();
        var cells = new int[rows, Columns];
        int sensitive = 0;

        int Intern(string text)
        {
            if (!indexes.TryGetValue(text, out int index))
            {
                index = unique.Count;
                indexes.Add(text, index);
                unique.Add(text);
            }

            return index;
        }

        for (int r = 0; r < rows; r++)
        {
            long n = r + 1;
            string a;
            if (r == 0)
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

            string c;
            if (r > 0 && n % 30 == 5)
            {
                c = FakeData.Sensitive((n / 30) + 7);
                sensitive++;
            }
            else
            {
                c = FakeData.Filler(n + 1);
            }

            cells[r, 0] = Intern(a);
            cells[r, 1] = Intern(r == 0 ? "Khu vực" : FakeData.Area(n));
            cells[r, 2] = Intern(r == 0 ? "Ghi chú" : c);
            cells[r, 3] = Intern(r == 0 ? "Mã hồ sơ" : $"HS-{n:D7}");
        }

        Save(path, cells, unique, rows);
        return (rows * Columns, sensitive);
    }

    /// <summary>Writes a file whose cells hold the given texts (at most four columns), so that a test can put its own text in an .xls.</summary>
    /// <param name="path">Where the file goes.</param>
    /// <param name="rows">The texts of each row; a missing cell is an empty text.</param>
    public static void WriteTexts(string path, IReadOnlyList<string[]> rows)
    {
        ArgumentOutOfRangeException.ThrowIfGreaterThan(rows.Count, LargeFileFactory.XlsRows);

        var indexes = new Dictionary<string, int>(StringComparer.Ordinal);
        var unique = new List<string>();
        var cells = new int[rows.Count, Columns];
        for (int r = 0; r < rows.Count; r++)
        {
            for (int c = 0; c < Columns; c++)
            {
                string text = c < rows[r].Length ? rows[r][c] : string.Empty;
                if (!indexes.TryGetValue(text, out int index))
                {
                    index = unique.Count;
                    indexes.Add(text, index);
                    unique.Add(text);
                }

                cells[r, c] = index;
            }
        }

        Save(path, cells, unique, rows.Count);
    }

    private static void Save(string path, int[,] cells, List<string> unique, int rows)
    {
        byte[] sheet = BuildSheet(cells, rows);
        byte[] globalsWithoutOffset = BuildGlobals(unique, rows * Columns, sheetOffset: 0);
        byte[] globals = BuildGlobals(unique, rows * Columns, (uint)globalsWithoutOffset.Length);

        var workbook = new byte[globals.Length + sheet.Length];
        globals.CopyTo(workbook, 0);
        sheet.CopyTo(workbook, globals.Length);

        byte[] file = CompoundFileTestBuilder.CreateWithStreams(512, interleave: false, new CompoundFileTestBuilder.StreamSpec("Workbook", workbook));
        File.WriteAllBytes(path, file);
    }

    private static byte[] BuildGlobals(List<string> strings, int totalReferences, uint sheetOffset)
    {
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream);

        WriteBof(writer, 0x0005);
        WriteRecord(writer, CodePage, BitConverter.GetBytes((ushort)1200));

        // One font: Arial 10 pt.
        byte[] font = new byte[16 + 5];
        BitConverter.GetBytes((ushort)200).CopyTo(font, 0);
        BitConverter.GetBytes((ushort)0x7FFF).CopyTo(font, 4);
        BitConverter.GetBytes((ushort)400).CopyTo(font, 6);
        font[14] = 5;
        Encoding.ASCII.GetBytes("Arial").CopyTo(font, 16);
        WriteRecord(writer, Font, font);

        // 15 style formats and one cell format whose parent is the first style.
        for (int i = 0; i < 16; i++)
        {
            byte[] xf = new byte[20];
            BitConverter.GetBytes(i < 15 ? (ushort)0xFFF5 : (ushort)0x0001).CopyTo(xf, 4);
            WriteRecord(writer, Xf, xf);
        }

        byte[] sheetName = Encoding.ASCII.GetBytes("Sheet1");
        byte[] boundSheet = new byte[8 + sheetName.Length];
        BitConverter.GetBytes(sheetOffset).CopyTo(boundSheet, 0);
        boundSheet[6] = (byte)sheetName.Length;
        sheetName.CopyTo(boundSheet, 8);
        WriteRecord(writer, BoundSheet, boundSheet);

        WriteSharedStrings(writer, strings, totalReferences);
        WriteRecord(writer, Eof, []);
        writer.Flush();
        return stream.ToArray();
    }

    // The table is split into records at the borders of the strings, so no string is cut in two.
    private static void WriteSharedStrings(BinaryWriter writer, List<string> strings, int totalReferences)
    {
        var chunk = new MemoryStream();
        var chunkWriter = new BinaryWriter(chunk);
        chunkWriter.Write(totalReferences);
        chunkWriter.Write(strings.Count);
        ushort type = Sst;
        foreach (string text in strings)
        {
            int size = 3 + (text.Length * 2);
            if (chunk.Length + size > MaxRecordBody)
            {
                chunkWriter.Flush();
                WriteRecord(writer, type, chunk.ToArray());
                chunk.SetLength(0);
                type = Continue;
            }

            chunkWriter.Write((ushort)text.Length);
            chunkWriter.Write((byte)1);
            chunkWriter.Write(Encoding.Unicode.GetBytes(text));
        }

        chunkWriter.Flush();
        WriteRecord(writer, type, chunk.ToArray());
    }

    private static byte[] BuildSheet(int[,] cells, int rows)
    {
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream);

        WriteBof(writer, 0x0010);

        byte[] dimensions = new byte[14];
        BitConverter.GetBytes((uint)rows).CopyTo(dimensions, 4);
        BitConverter.GetBytes((ushort)Columns).CopyTo(dimensions, 10);
        WriteRecord(writer, Dimensions, dimensions);

        for (int first = 0; first < rows; first += RowsPerBlock)
        {
            int last = Math.Min(first + RowsPerBlock, rows);
            for (int r = first; r < last; r++)
            {
                byte[] row = new byte[16];
                BitConverter.GetBytes((ushort)r).CopyTo(row, 0);
                BitConverter.GetBytes((ushort)Columns).CopyTo(row, 4);
                BitConverter.GetBytes((ushort)0x00FF).CopyTo(row, 6);
                BitConverter.GetBytes(0x00000100u).CopyTo(row, 12);
                WriteRecord(writer, Row, row);
            }

            for (int r = first; r < last; r++)
            {
                for (int c = 0; c < Columns; c++)
                {
                    byte[] label = new byte[10];
                    BitConverter.GetBytes((ushort)r).CopyTo(label, 0);
                    BitConverter.GetBytes((ushort)c).CopyTo(label, 2);
                    BitConverter.GetBytes(CellXf).CopyTo(label, 4);
                    BitConverter.GetBytes(cells[r, c]).CopyTo(label, 6);
                    WriteRecord(writer, LabelSst, label);
                }
            }
        }

        WriteRecord(writer, Eof, []);
        writer.Flush();
        return stream.ToArray();
    }

    private static void WriteBof(BinaryWriter writer, ushort substreamType)
    {
        byte[] body = new byte[16];
        BitConverter.GetBytes((ushort)0x0600).CopyTo(body, 0);
        BitConverter.GetBytes(substreamType).CopyTo(body, 2);
        BitConverter.GetBytes((ushort)0x0DBB).CopyTo(body, 4);
        BitConverter.GetBytes((ushort)0x07CC).CopyTo(body, 6);
        BitConverter.GetBytes(6u).CopyTo(body, 12);
        WriteRecord(writer, Bof, body);
    }

    private static void WriteRecord(BinaryWriter writer, ushort type, byte[] body)
    {
        writer.Write(type);
        writer.Write((ushort)body.Length);
        writer.Write(body);
    }
}
