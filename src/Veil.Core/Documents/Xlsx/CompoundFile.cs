using System.Text;

namespace Veil.Core.Documents.Xlsx;

/// <summary>
/// A minimal reader of OLE compound files (the container of .xls files and of password-protected Office files). It lists
/// the names of the streams in the directory, to tell an encrypted workbook from an old binary workbook, and reads the
/// content of one stream, to scan the records of a workbook.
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
    private const byte StorageObjectType = 1;
    private const byte StreamObjectType = 2;
    private const byte RootObjectType = 5;
    private const int NameFieldSize = 64;
    private const int MiniSectorSize = 64;
    private const int MiniSectorShift = 6;
    private const int StartSectorOffset = 0x74;
    private const int StreamSizeOffset = 0x78;

    // A workbook stream is a few MB at most; the cap keeps a forged size from asking for gigabytes.
    private const long MaxStreamSize = 512L * 1024 * 1024;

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
            return Search(stream, streamName, streamsOnly: true);
        }
        catch (Exception ex) when (ex is IOException or ArgumentException or OverflowException or InvalidOperationException)
        {
            return false;
        }
    }

    /// <summary>
    /// Tells whether the directory of a compound file lists at least one stream, whatever its name. A file whose directory
    /// cannot be read gives false, so a true answer shows that the container is intact and that the file is of some other format
    /// when the stream it should have is missing.
    /// </summary>
    /// <param name="stream">A seekable stream positioned anywhere; the position is not restored.</param>
    public static bool HasAnyStream(Stream stream)
    {
        ArgumentNullException.ThrowIfNull(stream);

        try
        {
            return Search(stream, streamName: null, streamsOnly: true);
        }
        catch (Exception ex) when (ex is IOException or ArgumentException or OverflowException or InvalidOperationException)
        {
            return false;
        }
    }

    /// <summary>
    /// Tells whether the directory of a compound file has a stream or a storage (a folder of streams) with the given name.
    /// Any damage or truncation of the container gives false.
    /// </summary>
    /// <param name="stream">A seekable stream positioned anywhere; the position is not restored.</param>
    /// <param name="entryName">Name of the stream or storage, for example <c>_VBA_PROJECT_CUR</c>.</param>
    public static bool HasEntry(Stream stream, string entryName)
    {
        ArgumentNullException.ThrowIfNull(stream);
        ArgumentException.ThrowIfNullOrEmpty(entryName);

        try
        {
            return Search(stream, entryName, streamsOnly: false);
        }
        catch (Exception ex) when (ex is IOException or ArgumentException or OverflowException or InvalidOperationException)
        {
            return false;
        }
    }

    /// <summary>
    /// Reads the whole content of a stream of a compound file, from the regular sectors or, for a stream smaller than the
    /// mini-stream cutoff, from the mini stream. Any damage (a broken or cyclic chain, a size beyond the file or beyond the
    /// size cap, truncation) gives false: the caller then treats the content as unknown.
    /// </summary>
    /// <param name="stream">A seekable stream positioned anywhere; the position is not restored.</param>
    /// <param name="streamName">Name of the stream, for example <c>Workbook</c>.</param>
    /// <param name="content">The bytes of the stream when the method returns true; empty otherwise.</param>
    public static bool TryReadStream(Stream stream, string streamName, out byte[] content)
    {
        ArgumentNullException.ThrowIfNull(stream);
        ArgumentException.ThrowIfNullOrEmpty(streamName);

        content = [];
        try
        {
            byte[]? bytes = ReadStream(stream, streamName);
            if (bytes is null)
            {
                return false;
            }

            content = bytes;
            return true;
        }
        catch (Exception ex) when (ex is IOException or ArgumentException or OverflowException or InvalidOperationException)
        {
            return false;
        }
    }

    private static byte[]? ReadStream(Stream stream, string streamName)
    {
        long fileLength = stream.Length;
        if (fileLength < HeaderSize)
        {
            return null;
        }

        byte[] header = new byte[HeaderSize];
        stream.Position = 0;
        stream.ReadExactly(header);
        if (!header.AsSpan(0, Signature.Length).SequenceEqual(Signature))
        {
            return null;
        }

        int sectorShift = BitConverter.ToUInt16(header, 0x1E);
        if (sectorShift is not (9 or 12) || BitConverter.ToUInt16(header, 0x20) != MiniSectorShift)
        {
            return null;
        }

        int sectorSize = 1 << sectorShift;

        // The header fills the first sector, so sector n is at (n + 1) * sectorSize.
        long sectorCount = (fileLength / sectorSize) - 1;
        uint fatSectorCount = BitConverter.ToUInt32(header, 0x2C);
        uint difatSectorCount = BitConverter.ToUInt32(header, 0x48);
        if (fatSectorCount > sectorCount || difatSectorCount > sectorCount)
        {
            return null;
        }

        uint firstDirectorySector = BitConverter.ToUInt32(header, 0x30);
        uint miniStreamCutoff = BitConverter.ToUInt32(header, 0x38);
        uint firstMiniFatSector = BitConverter.ToUInt32(header, 0x3C);
        uint miniFatSectorCount = BitConverter.ToUInt32(header, 0x40);
        uint firstDifatSector = BitConverter.ToUInt32(header, 0x44);

        List<uint> fatSectors = ReadFatSectorList(stream, header, sectorSize, fatSectorCount, firstDifatSector, difatSectorCount);
        if (fatSectors.Count != fatSectorCount)
        {
            return null;
        }

        uint[]? fat = ReadFat(stream, fatSectors, sectorSize, sectorCount);
        if (fat is null)
        {
            return null;
        }

        // The directory is a chain of sectors of 128-byte entries; its length is not stored, only its end marker.
        uint[]? directoryChain = FollowChain(fat, firstDirectorySector, sectorCount, requireEnd: true);
        if (directoryChain is null)
        {
            return null;
        }

        byte[] directory = ReadSectors(stream, directoryChain, sectorSize, (long)directoryChain.Length * sectorSize);
        if (!TryFindEntries(directory, streamName, sectorSize, out DirectoryEntry target, out DirectoryEntry root))
        {
            return null;
        }

        if (target.Size > MaxStreamSize || target.Size > fileLength)
        {
            return null;
        }

        if (target.Size >= miniStreamCutoff)
        {
            uint[]? chain = FollowChain(fat, target.StartSector, SectorsFor(target.Size, sectorSize), requireEnd: false);
            return chain is null ? null : ReadSectors(stream, chain, sectorSize, target.Size);
        }

        if (target.Size == 0)
        {
            return [];
        }

        // A small stream lives in the mini stream: the content of the root entry, cut into 64-byte mini sectors.
        if (root.Size > MaxStreamSize || root.Size > fileLength || miniFatSectorCount > sectorCount)
        {
            return null;
        }

        uint[]? miniStreamChain = FollowChain(fat, root.StartSector, SectorsFor(root.Size, sectorSize), requireEnd: false);
        uint[]? miniFatChain = FollowChain(fat, firstMiniFatSector, miniFatSectorCount, requireEnd: false);
        if (miniStreamChain is null || miniFatChain is null)
        {
            return null;
        }

        byte[] miniStream = ReadSectors(stream, miniStreamChain, sectorSize, root.Size);
        byte[] miniFatBytes = ReadSectors(stream, miniFatChain, sectorSize, (long)miniFatChain.Length * sectorSize);
        uint[] miniFat = new uint[miniFatBytes.Length / FatEntrySize];
        Buffer.BlockCopy(miniFatBytes, 0, miniFat, 0, miniFat.Length * FatEntrySize);

        long miniSectorCount = SectorsFor(target.Size, MiniSectorSize);
        uint[]? miniChain = FollowChain(miniFat, target.StartSector, miniSectorCount, requireEnd: false);
        if (miniChain is null)
        {
            return null;
        }

        var content = new byte[target.Size];
        for (int i = 0; i < miniChain.Length; i++)
        {
            long position = (long)miniChain[i] * MiniSectorSize;
            long length = Math.Min(MiniSectorSize, target.Size - ((long)i * MiniSectorSize));
            if (position + length > miniStream.Length)
            {
                return null;
            }

            Buffer.BlockCopy(miniStream, (int)position, content, i * MiniSectorSize, (int)length);
        }

        return content;
    }

    private static long SectorsFor(long size, int sectorSize) => (size + sectorSize - 1) / sectorSize;

    private static uint[]? ReadFat(Stream stream, List<uint> fatSectors, int sectorSize, long sectorCount)
    {
        long entryCount = (long)fatSectors.Count * (sectorSize / FatEntrySize);
        var fat = new uint[entryCount];
        byte[] sector = new byte[sectorSize];
        for (int i = 0; i < fatSectors.Count; i++)
        {
            if (fatSectors[i] >= sectorCount)
            {
                return null;
            }

            stream.Position = ((long)fatSectors[i] + 1) * sectorSize;
            stream.ReadExactly(sector);
            Buffer.BlockCopy(sector, 0, fat, i * sectorSize, sectorSize);
        }

        return fat;
    }

    /// <summary>
    /// Follows a chain of sectors through a FAT (or mini FAT). Returns null when the chain leaves the table or the file,
    /// visits a sector twice (a cycle) or, with <paramref name="requireEnd"/>, does not end within the limit.
    /// </summary>
    /// <param name="fat">The allocation table.</param>
    /// <param name="start">First sector of the chain.</param>
    /// <param name="limit">The number of sectors to take, or the most a chain may have when the end is required.</param>
    /// <param name="requireEnd">True to follow the chain to its end marker (a directory), false to take exactly the sectors a stream needs.</param>
    private static uint[]? FollowChain(uint[] fat, uint start, long limit, bool requireEnd)
    {
        if (limit == 0 && !requireEnd)
        {
            return [];
        }

        var visited = new bool[fat.Length];
        var chain = new List<uint>();
        uint current = start;
        while (current < FirstSpecialSector)
        {
            if (current >= fat.Length || visited[current] || chain.Count >= limit)
            {
                return null;
            }

            visited[current] = true;
            chain.Add(current);
            if (!requireEnd && chain.Count == limit)
            {
                return [.. chain];
            }

            current = fat[current];
        }

        // Reaching an end marker (or free/special entry) before the stream's last sector means the chain is too short.
        return requireEnd ? [.. chain] : null;
    }

    /// <summary>Reads sectors in chain order, joining sectors that follow each other on disk into one read.</summary>
    private static byte[] ReadSectors(Stream stream, uint[] chain, int sectorSize, long size)
    {
        var content = new byte[size];
        long written = 0;
        int index = 0;
        while (index < chain.Length && written < size)
        {
            int runEnd = index + 1;
            while (runEnd < chain.Length && chain[runEnd] == chain[runEnd - 1] + 1)
            {
                runEnd++;
            }

            long runBytes = Math.Min((long)(runEnd - index) * sectorSize, size - written);
            stream.Position = ((long)chain[index] + 1) * sectorSize;
            stream.ReadExactly(content.AsSpan((int)written, (int)runBytes));
            written += runBytes;
            index = runEnd;
        }

        return content;
    }

    private static bool TryFindEntries(
        byte[] directory, string streamName, int sectorSize, out DirectoryEntry target, out DirectoryEntry root)
    {
        target = default;
        root = default;
        bool foundTarget = false;
        bool foundRoot = false;
        for (int offset = 0; offset + DirectoryEntrySize <= directory.Length; offset += DirectoryEntrySize)
        {
            ReadOnlySpan<byte> entry = directory.AsSpan(offset, DirectoryEntrySize);
            if (!foundRoot && offset == 0 && entry[NameFieldSize + 2] == RootObjectType)
            {
                root = ReadEntry(entry, sectorSize);
                foundRoot = true;
            }
            else if (!foundTarget && IsNamed(entry, streamName, streamsOnly: true))
            {
                target = ReadEntry(entry, sectorSize);
                foundTarget = true;
            }
        }

        return foundTarget && foundRoot;
    }

    private static DirectoryEntry ReadEntry(ReadOnlySpan<byte> entry, int sectorSize)
    {
        uint start = BitConverter.ToUInt32(entry[StartSectorOffset..]);

        // Version 3 files (512-byte sectors) must ignore the high half of the size: writers leave garbage there.
        ulong size = BitConverter.ToUInt64(entry[StreamSizeOffset..]);
        if (sectorSize == 512)
        {
            size &= 0xFFFFFFFF;
        }

        return new DirectoryEntry(start, size > long.MaxValue ? long.MaxValue : (long)size);
    }

    private readonly record struct DirectoryEntry(uint StartSector, long Size);

    private static bool Search(Stream stream, string? streamName, bool streamsOnly)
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
                if (IsNamed(sector.AsSpan(offset, DirectoryEntrySize), streamName, streamsOnly))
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

    private static bool IsNamed(ReadOnlySpan<byte> entry, string? streamName, bool streamsOnly)
    {
        int nameLength = BitConverter.ToUInt16(entry[NameFieldSize..]);
        byte objectType = entry[NameFieldSize + 2];
        bool typeMatches = objectType == StreamObjectType || (!streamsOnly && objectType == StorageObjectType);
        if (!typeMatches || nameLength < 2 || nameLength > NameFieldSize)
        {
            return false;
        }

        // No name given: any stream will do.
        if (streamName is null)
        {
            return true;
        }

        // The length counts the terminating null character.
        return Encoding.Unicode.GetString(entry[..(nameLength - 2)]).Equals(streamName, StringComparison.Ordinal);
    }
}
