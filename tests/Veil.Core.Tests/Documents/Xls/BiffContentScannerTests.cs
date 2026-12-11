using Veil.Core.Documents.Xls;
using Veil.Core.Tests.Documents.Xlsx;
using Xunit;

namespace Veil.Core.Tests.Documents.Xls;

public sealed class BiffContentScannerTests
{
    private const ushort Bof = 0x0809;
    private const ushort Eof = 0x000A;
    private const ushort Formula = 0x0006;
    private const ushort Name = 0x0018;
    private const ushort Note = 0x001C;
    private const ushort FilePass = 0x002F;
    private const ushort Obj = 0x005D;
    private const ushort BoundSheet = 0x0085;
    private const ushort Hyperlink = 0x01B8;
    private const ushort DataValidation = 0x01BE;

    private static byte[] Record(ushort type, params byte[] body)
    {
        var bytes = new byte[4 + body.Length];
        BitConverter.GetBytes(type).CopyTo(bytes, 0);
        BitConverter.GetBytes((ushort)body.Length).CopyTo(bytes, 2);
        body.CopyTo(bytes, 4);
        return bytes;
    }

    private static byte[] Workbook(params byte[][] records) => [.. records.SelectMany(record => record)];

    private static byte[] Bof8() => Record(Bof, [0x00, 0x06, 0x05, 0x00, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0]);

    private static byte[] Bof5() => Record(Bof, [0x00, 0x05, 0x05, 0x00, 0, 0, 0, 0, 0, 0, 0, 0]);

    private static byte[] ObjOfType(ushort objectType)
    {
        // ftCmo: ft 0x15, cb 0x12, then the object type.
        var body = new byte[22];
        BitConverter.GetBytes((ushort)0x15).CopyTo(body, 0);
        BitConverter.GetBytes((ushort)0x12).CopyTo(body, 2);
        BitConverter.GetBytes(objectType).CopyTo(body, 4);
        return Record(Obj, body);
    }

    private static byte[] NameWithFlags(ushort flags) => Record(Name, [(byte)(flags & 0xFF), (byte)(flags >> 8), 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0]);

    private static byte[] Sheet(byte sheetType) => Record(BoundSheet, [0, 0, 0, 0, 0, sheetType, 1, 0x53]);

    private static XlsLostContent ScanStream(string streamName, byte[] stream, int sectorSize = 512, params string[] otherEntries)
    {
        var streams = new List<CompoundFileTestBuilder.StreamSpec> { new(streamName, stream) };
        streams.AddRange(otherEntries.Select(entry => new CompoundFileTestBuilder.StreamSpec(entry, [1, 2, 3])));
        byte[] file = CompoundFileTestBuilder.CreateWithStreams(sectorSize, interleave: false, [.. streams]);
        return BiffContentScanner.Scan(new MemoryStream(file));
    }

    private static XlsLostContent Scan(params byte[][] records) => ScanStream("Workbook", Workbook(records));

    [Fact]
    public void Scan_WorkbookWithoutLostParts_CountsNothing()
    {
        XlsLostContent result = Scan(Bof8(), Sheet(0), Record(Eof));

        Assert.True(result.IsKnown);
        Assert.Equal(new XlsLostContent(true, 0, 0, 0, 0, 0, 0, 0, false), result);
        Assert.False(result.HasAny);
    }

    [Fact]
    public void Scan_EveryKindOfLostPart_CountsEach()
    {
        XlsLostContent result = Scan(
            Bof8(),
            Sheet(0),
            Sheet(2),
            Sheet(2),
            NameWithFlags(0),
            NameWithFlags(0),
            NameWithFlags(0),
            Record(Eof),
            Bof8(),
            Record(Formula, new byte[20]),
            Record(Formula, new byte[20]),
            Record(Note, new byte[10]),
            ObjOfType(0x08),
            ObjOfType(0x06),
            ObjOfType(0x05),
            ObjOfType(0x19),
            Record(Hyperlink, new byte[32]),
            Record(Hyperlink, new byte[32]),
            Record(DataValidation, new byte[20]),
            Record(Eof));

        Assert.Equal(new XlsLostContent(true, 2, 1, 3, 2, 1, 3, 2, false), result);
        Assert.True(result.HasAny);
    }

    [Fact]
    public void Scan_CommentObjects_AreNotDrawingObjects()
    {
        XlsLostContent result = Scan(Bof8(), Record(Eof), Bof8(), ObjOfType(0x19), Record(Note, new byte[10]), ObjOfType(0x19), Record(Note, new byte[10]), Record(Eof));

        Assert.Equal(2, result.Comments);
        Assert.Equal(0, result.DrawingObjects);
    }

    // An OBJ of a combo box: ftCmo, then ftLbsData with the formula size, line count, selection, flags, edit id and drop style.
    private static byte[] ComboBox(ushort dropStyle, ushort formulaSize = 0)
    {
        var body = new List<byte>();
        body.AddRange([0x15, 0x00, 0x12, 0x00, 0x14, 0x00, 0x01, 0x00]);
        body.AddRange(new byte[14]);
        body.AddRange([0x0C, 0x00, 0x14, 0x00]);
        body.AddRange(new byte[0x14]);
        body.AddRange([0x13, 0x00, 0xEE, 0x1F]);
        body.AddRange(BitConverter.GetBytes(formulaSize));
        body.AddRange(new byte[formulaSize]);
        body.AddRange([0, 0, 4, 0, 1, 3, 0, 0]);
        body.AddRange(BitConverter.GetBytes(dropStyle));
        body.AddRange([8, 0, 0, 0, 0, 0]);
        return Record(Obj, [.. body]);
    }

    [Theory]
    [InlineData((ushort)2)]
    [InlineData((ushort)6)]
    public void Scan_AutoFilterDropDowns_AreNotDrawingObjects(ushort dropStyle)
    {
        XlsLostContent result = Scan(Bof8(), Record(Eof), Bof8(), ComboBox(dropStyle), ComboBox(dropStyle), Record(Eof));

        Assert.Equal(0, result.DrawingObjects);
    }

    [Theory]
    [InlineData((ushort)0, (ushort)0)]
    [InlineData((ushort)1, (ushort)0)]
    [InlineData((ushort)2, (ushort)6)]
    public void Scan_FormControlComboBoxes_AreDrawingObjects(ushort dropStyle, ushort formulaSize)
    {
        XlsLostContent result = Scan(Bof8(), Record(Eof), Bof8(), ComboBox(dropStyle, formulaSize), Record(Eof));

        Assert.Equal(1, result.DrawingObjects);
    }

    [Fact]
    public void Scan_ComboBoxWithoutListData_IsADrawingObject()
    {
        // ftCmo only: the style cannot be read, so the object is kept in the count.
        XlsLostContent result = Scan(Bof8(), Record(Eof), Bof8(), ObjOfType(0x14), Record(Eof));

        Assert.Equal(1, result.DrawingObjects);
    }

    [Fact]
    public void Scan_AutoFilterFixture_CountsNoDrawingObjects()
    {
        using FileStream file = XlsFixtures.Open("autofilter.xls");

        XlsLostContent result = BiffContentScanner.Scan(file);

        Assert.True(result.IsKnown);
        Assert.Equal(0, result.DrawingObjects);
    }

    [Fact]
    public void Scan_BuiltInNames_AreNotDefinedNames()
    {
        // fBuiltin is bit 5: print area, print titles and filter ranges are written like this.
        XlsLostContent result = Scan(Bof8(), NameWithFlags(0x0020), NameWithFlags(0x0021), NameWithFlags(0x0001), Record(Eof));

        Assert.Equal(1, result.DefinedNames);
    }

    [Theory]
    [InlineData(0x0006)]
    [InlineData(0x0206)]
    [InlineData(0x0406)]
    public void Scan_FormulaRecordOfAnyVersion_CountsAFormula(ushort type)
    {
        XlsLostContent result = Scan(Bof8(), Record(Eof), Bof8(), Record(type, new byte[20]), Record(Eof));

        Assert.Equal(1, result.Formulas);
    }

    [Fact]
    public void Scan_ChartSheet_IsCountedAndMacroSheetMeansMacros()
    {
        XlsLostContent chart = Scan(Bof8(), Sheet(0), Sheet(2), Record(Eof));
        XlsLostContent macro = Scan(Bof8(), Sheet(0), Sheet(1), Record(Eof));
        XlsLostContent module = Scan(Bof8(), Sheet(6), Record(Eof));

        Assert.Equal(1, chart.ChartSheets);
        Assert.False(chart.HasMacros);
        Assert.Equal(0, macro.ChartSheets);
        Assert.True(macro.HasMacros);
        Assert.True(module.HasMacros);
        Assert.True(macro.HasAny);
    }

    [Fact]
    public void Scan_VbaProjectStorage_MeansMacros()
    {
        XlsLostContent result = ScanStream("Workbook", Workbook(Bof8(), Record(Eof)), 512, "_VBA_PROJECT_CUR");

        Assert.True(result.IsKnown);
        Assert.True(result.HasMacros);
        Assert.True(result.HasAny);
    }

    [Fact]
    public void Scan_Excel5BookStream_IsScanned()
    {
        XlsLostContent result = ScanStream("Book", Workbook(Bof5(), NameWithFlags(0), Record(Eof), Bof5(), Record(0x0406, new byte[20]), Record(Note, new byte[10]), Record(Eof)));

        Assert.Equal(new XlsLostContent(true, 1, 1, 0, 0, 0, 1, 0, false), result);
    }

    [Fact]
    public void Scan_BothWorkbookAndBookStreams_PrefersTheWorkbookStream()
    {
        byte[] file = CompoundFileTestBuilder.CreateWithStreams(
            512,
            interleave: false,
            new CompoundFileTestBuilder.StreamSpec("Book", Workbook(Bof5(), Record(Eof))),
            new CompoundFileTestBuilder.StreamSpec("Workbook", Workbook(Bof8(), Record(Hyperlink, new byte[32]), Record(Eof))));

        XlsLostContent result = BiffContentScanner.Scan(new MemoryStream(file));

        Assert.Equal(1, result.Hyperlinks);
    }

    [Theory]
    [InlineData(512)]
    [InlineData(4096)]
    public void Scan_LargeWorkbookInRegularSectors_CountsEveryRecord(int sectorSize)
    {
        var records = new List<byte[]> { Bof8(), Record(Eof), Bof8() };
        records.AddRange(Enumerable.Range(0, 1500).Select(_ => Record(Formula, new byte[20])));
        records.Add(Record(Eof));

        XlsLostContent result = ScanStream("Workbook", Workbook([.. records]), sectorSize);

        Assert.Equal(1500, result.Formulas);
    }

    [Fact]
    public void Scan_ZerosAfterTheLastRecord_AreIgnored()
    {
        byte[] stream = [.. Workbook(Bof8(), Record(Formula, new byte[20]), Record(Eof)), .. new byte[40]];

        XlsLostContent result = ScanStream("Workbook", stream);

        Assert.True(result.IsKnown);
        Assert.Equal(1, result.Formulas);
    }

    [Fact]
    public void Scan_GarbageAfterTheLastRecord_IsUnknown()
    {
        byte[] stream = [.. Workbook(Bof8(), Record(Eof)), 0, 0, 0, 0, 1, 2, 3];

        Assert.Same(XlsLostContent.Unknown, ScanStream("Workbook", stream));
    }

    [Fact]
    public void Scan_EncryptedWorkbook_IsUnknown()
    {
        XlsLostContent result = Scan(Bof8(), Record(FilePass, new byte[54]), Record(Eof));

        Assert.False(result.IsKnown);
        Assert.False(result.HasAny);
    }

    [Fact]
    public void Scan_RecordCutShort_IsUnknown()
    {
        byte[] whole = Workbook(Bof8(), Record(Formula, new byte[20]), Record(Eof));

        Assert.Same(XlsLostContent.Unknown, ScanStream("Workbook", whole[..^10]));
    }

    [Fact]
    public void Scan_NoEndOfFile_IsUnknown()
    {
        Assert.Same(XlsLostContent.Unknown, Scan(Bof8(), Record(Formula, new byte[20])));
    }

    [Fact]
    public void Scan_FirstRecordIsNotABof_IsUnknown()
    {
        Assert.Same(XlsLostContent.Unknown, Scan(Record(Formula, new byte[20]), Record(Eof)));
    }

    [Fact]
    public void Scan_OldBiffVersion_IsUnknown()
    {
        byte[] oldBof = Record(Bof, [0x00, 0x04, 0x05, 0x00]);

        Assert.Same(XlsLostContent.Unknown, Scan(oldBof, Record(Eof)));
    }

    [Theory]
    [InlineData(Obj, 3)]
    [InlineData(Name, 1)]
    [InlineData(BoundSheet, 4)]
    public void Scan_RecordTooShortToRead_IsUnknown(ushort type, int length)
    {
        Assert.Same(XlsLostContent.Unknown, Scan(Bof8(), Record(type, new byte[length]), Record(Eof)));
    }

    [Fact]
    public void Scan_EmptyWorkbookStream_IsUnknown()
    {
        Assert.Same(XlsLostContent.Unknown, ScanStream("Workbook", []));
    }

    [Fact]
    public void Scan_CompoundFileWithoutWorkbookStream_IsUnknown()
    {
        byte[] file = CompoundFileTestBuilder.Create("WordDocument");

        Assert.Same(XlsLostContent.Unknown, BiffContentScanner.Scan(new MemoryStream(file)));
    }

    [Fact]
    public void Scan_NotACompoundFile_IsUnknown()
    {
        Assert.Same(XlsLostContent.Unknown, BiffContentScanner.Scan(new MemoryStream([.. "PK\u0003\u0004 not a compound file"u8, .. new byte[600]])));
    }

    [Fact]
    public void Scan_NullStream_Throws()
    {
        Assert.Throws<ArgumentNullException>(() => BiffContentScanner.Scan(null!));
    }

    [Fact]
    public void Scan_BasicFixture_CountsOnlyTheFormulas()
    {
        using FileStream file = XlsFixtures.Open("basic.xls");

        XlsLostContent result = BiffContentScanner.Scan(file);

        // Three formulas were written: =NA(), the text formula and the numeric formula.
        Assert.Equal(new XlsLostContent(true, 3, 0, 0, 0, 0, 0, 0, false), result);
    }

    [Fact]
    public void Scan_LostPartsFixture_CountsEachKindOnce()
    {
        using FileStream file = XlsFixtures.Open("lost-parts.xls");

        XlsLostContent result = BiffContentScanner.Scan(file);

        // One comment, 3 drawing objects (picture, text box, embedded chart), one mailto link, one list validation,
        // one user name and one chart sheet.
        Assert.Equal(new XlsLostContent(true, 0, 1, 3, 1, 1, 1, 1, false), result);
    }

    [Fact]
    public void Scan_Excel95Fixture_ReadsTheBookStream()
    {
        using FileStream file = XlsFixtures.Open("excel95.xls");

        XlsLostContent result = BiffContentScanner.Scan(file);

        // One SUM formula, one comment and one user name.
        Assert.Equal(new XlsLostContent(true, 1, 1, 0, 0, 0, 1, 0, false), result);
    }

    [Fact]
    public void Scan_EmptyFixture_FindsNothing()
    {
        using FileStream file = XlsFixtures.Open("empty.xls");

        XlsLostContent result = BiffContentScanner.Scan(file);

        Assert.True(result.IsKnown);
        Assert.False(result.HasAny);
    }

    [Fact]
    public void Scan_EncryptedFixture_IsUnknown()
    {
        using FileStream file = XlsFixtures.Open("encrypted.xls");

        Assert.Same(XlsLostContent.Unknown, BiffContentScanner.Scan(file));
    }
}
