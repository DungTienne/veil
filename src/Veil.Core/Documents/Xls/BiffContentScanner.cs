using System.Buffers.Binary;
using Veil.Core.Documents.Xlsx;

namespace Veil.Core.Documents.Xls;

/// <summary>
/// Counts, in the BIFF records of an .xls workbook, the parts that the .xlsx copy does not keep (see
/// <see cref="XlsLostContent"/>). It only looks at record types and a few flags; it never reads cell values, so nothing
/// sensitive is held or logged. Any trouble gives <see cref="XlsLostContent.Unknown"/>.
/// </summary>
internal static class BiffContentScanner
{
    private const string WorkbookStream = "Workbook";
    private const string BookStream = "Book";
    private const string VbaStorage = "_VBA_PROJECT_CUR";

    private const int RecordHeaderSize = 4;

    // Record types of [MS-XLS] 2.3.
    private const ushort Bof = 0x0809;
    private const ushort Eof = 0x000A;
    private const ushort FilePass = 0x002F;
    private const ushort Formula = 0x0006;
    private const ushort Name = 0x0018;
    private const ushort Note = 0x001C;
    private const ushort Obj = 0x005D;
    private const ushort BoundSheet = 0x0085;
    private const ushort HyperlinkRecord = 0x01B8;
    private const ushort DataValidation = 0x01BE;

    // Excel 5 to 2003 write the formula record under the type of a later version too (0x0206 in BIFF3, 0x0406 in BIFF4).
    private const ushort FormulaBiff3 = 0x0206;
    private const ushort FormulaBiff4 = 0x0406;

    private const ushort Biff5 = 0x0500;
    private const ushort Biff8 = 0x0600;

    // OBJ: the object type sits at offset 4 in both layouts (BIFF8: after the ft and cb of the ftCmo; BIFF5: after cObj).
    private const int ObjTypeOffset = 4;
    private const ushort CommentObject = 0x0019;
    private const ushort ComboBoxObject = 0x0014;

    // BIFF8 objects hold sub-records (ft, cb, data): the common object data first (ftCmo), then, for a combo box, the list data
    // (ftLbsData). AutoFilter drop-down arrows are combo boxes of the "simple drop-down" style, which no form control uses.
    private const int FirstSubRecordOffset = 4 + 0x12;
    private const int SubRecordHeaderSize = 4;
    private const ushort ListDataSubRecord = 0x0013;
    private const int DropStyleOffset = 14;
    private const int DropStyleMask = 0x0003;
    private const ushort SimpleDropStyle = 2;

    // NAME: fBuiltin is bit 5 of the first flag word.
    private const ushort BuiltinNameFlag = 0x0020;

    // BOUNDSHEET: the sheet type is the byte after the position and the visibility byte (BIFF5: the high byte of the flags).
    private const int SheetTypeOffset = 5;
    private const byte MacroSheet = 1;
    private const byte ChartSheet = 2;
    private const byte VisualBasicModule = 6;

    /// <summary>Scans a compound file that should hold an .xls workbook.</summary>
    /// <param name="stream">A seekable stream positioned anywhere; the position is not restored.</param>
    /// <returns>The counts, or <see cref="XlsLostContent.Unknown"/> when the stream is not a readable .xls workbook.</returns>
    public static XlsLostContent Scan(Stream stream)
    {
        ArgumentNullException.ThrowIfNull(stream);

        if (!CompoundFile.TryReadStream(stream, WorkbookStream, out byte[] records)
            && !CompoundFile.TryReadStream(stream, BookStream, out records))
        {
            return XlsLostContent.Unknown;
        }

        bool hasVbaProject = CompoundFile.HasEntry(stream, VbaStorage);
        return Count(records, hasVbaProject);
    }

    // An OBJ record is user content unless it is the box of a comment or the drop-down arrow of an AutoFilter.
    private static bool IsDrawingObject(ReadOnlySpan<byte> body)
    {
        ushort objectType = BinaryPrimitives.ReadUInt16LittleEndian(body[ObjTypeOffset..]);
        return objectType != CommentObject && !(objectType == ComboBoxObject && IsSimpleDropDown(body));
    }

    private static bool IsSimpleDropDown(ReadOnlySpan<byte> body)
    {
        int position = FirstSubRecordOffset;
        while (position + SubRecordHeaderSize <= body.Length)
        {
            ushort type = BinaryPrimitives.ReadUInt16LittleEndian(body[position..]);
            int length = BinaryPrimitives.ReadUInt16LittleEndian(body[(position + 2)..]);
            if (type == ListDataSubRecord)
            {
                // The style follows the formula size, the line count, the selection, the flags and the edit id; a combo box that
                // takes its items from a range (formula size > 0) is a form control, whatever its style.
                ReadOnlySpan<byte> data = body[position..];
                return data.Length >= DropStyleOffset + 2
                    && BinaryPrimitives.ReadUInt16LittleEndian(data[SubRecordHeaderSize..]) == 0
                    && (BinaryPrimitives.ReadUInt16LittleEndian(data[DropStyleOffset..]) & DropStyleMask) == SimpleDropStyle;
            }

            if (type == 0)
            {
                return false;
            }

            position += SubRecordHeaderSize + length;
        }

        return false;
    }

    private static XlsLostContent Count(ReadOnlySpan<byte> data, bool hasVbaProject)
    {
        int formulas = 0;
        int comments = 0;
        int drawingObjects = 0;
        int hyperlinks = 0;
        int dataValidations = 0;
        int definedNames = 0;
        int chartSheets = 0;
        bool hasMacroSheet = false;
        bool sawEof = false;

        int position = 0;
        while (position + RecordHeaderSize <= data.Length)
        {
            ushort type = BinaryPrimitives.ReadUInt16LittleEndian(data[position..]);
            int length = BinaryPrimitives.ReadUInt16LittleEndian(data[(position + 2)..]);

            // Zeros after the last record are padding; the stream must end there.
            if (type == 0 && length == 0)
            {
                if (!sawEof || data[position..].IndexOfAnyExcept((byte)0) >= 0)
                {
                    return XlsLostContent.Unknown;
                }

                break;
            }

            int bodyStart = position + RecordHeaderSize;
            if (bodyStart + length > data.Length)
            {
                return XlsLostContent.Unknown;
            }

            ReadOnlySpan<byte> body = data.Slice(bodyStart, length);

            // The first record of a workbook is the BOF of its version; any other beginning is not a workbook we know.
            if (position == 0 && (type != Bof || length < 2 || BinaryPrimitives.ReadUInt16LittleEndian(body) is not (Biff5 or Biff8)))
            {
                return XlsLostContent.Unknown;
            }

            switch (type)
            {
                case FilePass:
                    // Encrypted: the records after this one are encrypted and their flags cannot be read.
                    return XlsLostContent.Unknown;
                case Eof:
                    sawEof = true;
                    break;
                case Formula or FormulaBiff3 or FormulaBiff4:
                    formulas++;
                    break;
                case Note:
                    comments++;
                    break;
                case Obj:
                    // A comment is stored as a note plus a text-box object; only the note counts, as a comment.
                    if (length < ObjTypeOffset + 2)
                    {
                        return XlsLostContent.Unknown;
                    }

                    if (IsDrawingObject(body))
                    {
                        drawingObjects++;
                    }

                    break;
                case HyperlinkRecord:
                    hyperlinks++;
                    break;
                case DataValidation:
                    dataValidations++;
                    break;
                case Name:
                    if (length < 2)
                    {
                        return XlsLostContent.Unknown;
                    }

                    if ((BinaryPrimitives.ReadUInt16LittleEndian(body) & BuiltinNameFlag) == 0)
                    {
                        definedNames++;
                    }

                    break;
                case BoundSheet:
                    if (length <= SheetTypeOffset)
                    {
                        return XlsLostContent.Unknown;
                    }

                    byte sheetType = body[SheetTypeOffset];
                    if (sheetType == ChartSheet)
                    {
                        chartSheets++;
                    }
                    else if (sheetType is MacroSheet or VisualBasicModule)
                    {
                        hasMacroSheet = true;
                    }

                    break;
            }

            position = bodyStart + length;
        }

        // A workbook ends with the EOF of its last sheet; without one the stream was cut.
        if (!sawEof)
        {
            return XlsLostContent.Unknown;
        }

        return new XlsLostContent(
            IsKnown: true,
            formulas,
            comments,
            drawingObjects,
            hyperlinks,
            dataValidations,
            definedNames,
            chartSheets,
            HasMacros: hasVbaProject || hasMacroSheet);
    }
}
