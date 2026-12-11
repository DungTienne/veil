using System.Text;

namespace Veil.Core.Documents.Xlsx;

/// <summary>
/// A minimal reader of OLE compound files (the container of .xls files and of password-protected Office files). It only
/// lists the names of the streams in the directory, to tell an encrypted workbook from an old binary workbook.
/// </summary>
internal static class CompoundFile
{
    /// <summary>The first bytes of every compound file.</summary>
    public static ReadOnlySpan<byte> Signature => [0xD0, 0xCF, 0x11, 0xE0, 0xA1, 0xB1, 0x1A, 0xE1];

    private const int HeaderSize = 512;
    private const int DirectoryEntrySize = 128;
    private const int FatEntrySize = 4;
    private const int HeaderFatSlots = 109;
    private const int MaxSectors = 1 << 22;
    private const uint FirstSpecialSector = 0xFFFFFFFA;
    private const byte StreamObjectType = 2;
    private const int NameFieldSize = 64;

    /// <summary>
    /// Tells whether the directory of a compound file has a stream with the given name. Any damage or truncation of the
    /// container gives false: the caller then treats the file as some other compound file.
    /// </summary>
    /// <param name="stream">A seekable stream positioned anywhere; the position is not restored.</param>
    /// <param name="streamName">Name of the stream, for example <c>EncryptionInfo</c>.</param>
    public static bool HasStream(Stream stream, string streamName)
    {
        ArgumentNullException.ThrowIfNull(stream);
        ArgumentException.ThrowIfNullOrEmpty(streamName);

        try
        {
            return Search(stream, streamName);
        }
        catch (Exception ex) when (ex is IOException or ArgumentException or OverflowException or InvalidOperationException)
        {
            return false;
        }
    }

    private static bool Search(Stream stream, string streamName)
    {
        byte[] header = new byte[HeaderSize];
        stream.Position = 0;
        stream.ReadExactly(header);

        int sectorShift = BitConverter.ToUInt16(header, 0x1E);
        if (sectorShift is not (9 or 12))
        {
            return false;
        }

        int sectorSize = 1 << sectorShift;
        uint fatSectorCount = BitConverter.ToUInt32(header, 0x2C);
        uint firstDirectorySector = BitConverter.ToUInt32(header, 0x30);
        uint firstDifatSector = BitConverter.ToUInt32(header, 0x44);
        uint difatSectorCount = BitConverter.ToUInt32(header, 0x48);

        List<uint> fatSectors = ReadFatSectorList(stream, header, sectorSize, fatSectorCount, firstDifatSector, difatSectorCount);
        int entriesPerFatSector = sectorSize / FatEntrySize;

        byte[] entry = new byte[FatEntrySize];
        byte[] sector = new byte[sectorSize];
        uint current = firstDirectorySector;
        for (int visited = 0; current < FirstSpecialSector && visited < MaxSectors; visited++)
        {
            stream.Position = ((long)current + 1) * sectorSize;
            stream.ReadExactly(sector);
            for (int offset = 0; offset + DirectoryEntrySize <= sectorSize; offset += DirectoryEntrySize)
            {
                if (IsStreamNamed(sector.AsSpan(offset, DirectoryEntrySize), streamName))
                {
                    return true;
                }
            }

            // The next sector of the directory chain is the FAT entry of the current one.
            uint fatIndex = current / (uint)entriesPerFatSector;
            if (fatIndex >= fatSectors.Count)
            {
                return false;
            }

            stream.Position = (((long)fatSectors[(int)fatIndex] + 1) * sectorSize) + (current % entriesPerFatSector * FatEntrySize);
            stream.ReadExactly(entry);
            current = BitConverter.ToUInt32(entry);
        }

        return false;
    }

    private static List<uint> ReadFatSectorList(
        Stream stream, byte[] header, int sectorSize, uint fatSectorCount, uint firstDifatSector, uint difatSectorCount)
    {
        var fatSectors = new List<uint>();
        for (int slot = 0; slot < HeaderFatSlots && fatSectors.Count < fatSectorCount; slot++)
        {
            uint value = BitConverter.ToUInt32(header, 0x4C + (slot * FatEntrySize));
            if (value >= FirstSpecialSector)
            {
                break;
            }

            fatSectors.Add(value);
        }

        // Large files list further FAT sectors in a chain of DIFAT sectors; the last entry of each points to the next.
        byte[] sector = new byte[sectorSize];
        uint difat = firstDifatSector;
        for (uint i = 0; i < difatSectorCount && difat < FirstSpecialSector && fatSectors.Count < fatSectorCount; i++)
        {
            stream.Position = ((long)difat + 1) * sectorSize;
            stream.ReadExactly(sector);
            int entries = (sectorSize / FatEntrySize) - 1;
            for (int slot = 0; slot < entries && fatSectors.Count < fatSectorCount; slot++)
            {
                uint value = BitConverter.ToUInt32(sector, slot * FatEntrySize);
                if (value >= FirstSpecialSector)
                {
                    break;
                }

                fatSectors.Add(value);
            }

            difat = BitConverter.ToUInt32(sector, entries * FatEntrySize);
        }

        return fatSectors;
    }

    private static bool IsStreamNamed(ReadOnlySpan<byte> entry, string streamName)
    {
        int nameLength = BitConverter.ToUInt16(entry[NameFieldSize..]);
        if (entry[NameFieldSize + 2] != StreamObjectType || nameLength < 2 || nameLength > NameFieldSize)
        {
            return false;
        }

        // The length counts the terminating null character.
        return Encoding.Unicode.GetString(entry[..(nameLength - 2)]).Equals(streamName, StringComparison.Ordinal);
    }
}
