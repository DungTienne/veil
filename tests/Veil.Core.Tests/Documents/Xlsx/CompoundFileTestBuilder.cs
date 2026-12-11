using System.Text;

namespace Veil.Core.Tests.Documents.Xlsx;

/// <summary>Builds a tiny OLE compound file (512-byte sectors) whose directory lists the given stream names and nothing else.</summary>
internal static class CompoundFileTestBuilder
{
    private const int SectorSize = 512;
    private const uint EndOfChain = 0xFFFFFFFE;
    private const uint FatSector = 0xFFFFFFFD;
    private const uint DifatSector = 0xFFFFFFFC;
    private const uint Free = 0xFFFFFFFF;

    /// <summary>Creates the bytes of the file: a header, one FAT sector and one directory sector.</summary>
    /// <param name="streamNames">Names of the streams to list (at most three).</param>
    public static byte[] Create(params string[] streamNames)
    {
        var file = new byte[SectorSize * 3];
        byte[] signature = [0xD0, 0xCF, 0x11, 0xE0, 0xA1, 0xB1, 0x1A, 0xE1];
        signature.CopyTo(file, 0);
        BitConverter.GetBytes((ushort)0x003E).CopyTo(file, 0x18);
        BitConverter.GetBytes((ushort)3).CopyTo(file, 0x1A);
        BitConverter.GetBytes((ushort)0xFFFE).CopyTo(file, 0x1C);
        BitConverter.GetBytes((ushort)9).CopyTo(file, 0x1E);
        BitConverter.GetBytes((ushort)6).CopyTo(file, 0x20);
        BitConverter.GetBytes(1u).CopyTo(file, 0x2C);          // one FAT sector
        BitConverter.GetBytes(1u).CopyTo(file, 0x30);          // the directory starts in sector 1
        BitConverter.GetBytes(4096u).CopyTo(file, 0x38);
        BitConverter.GetBytes(EndOfChain).CopyTo(file, 0x3C);  // no mini FAT
        BitConverter.GetBytes(EndOfChain).CopyTo(file, 0x44);  // no DIFAT sectors
        BitConverter.GetBytes(0u).CopyTo(file, 0x4C);          // FAT sector list: sector 0
        for (int slot = 1; slot < 109; slot++)
        {
            BitConverter.GetBytes(Free).CopyTo(file, 0x4C + (slot * 4));
        }

        // Sector 0 is the FAT: itself, then the directory (one sector, end of chain).
        int fat = SectorSize;
        for (int entry = 0; entry < SectorSize / 4; entry++)
        {
            uint value = entry switch { 0 => FatSector, 1 => EndOfChain, _ => Free };
            BitConverter.GetBytes(value).CopyTo(file, fat + (entry * 4));
        }

        int directory = SectorSize * 2;
        WriteEntry(file, directory, "Root Entry", 5);
        for (int i = 0; i < streamNames.Length && i < 3; i++)
        {
            WriteEntry(file, directory + ((i + 1) * 128), streamNames[i], 2);
        }

        return file;
    }

    /// <summary>A stream to put in a compound file.</summary>
    /// <param name="Name">The name in the directory.</param>
    /// <param name="Content">The bytes of the stream.</param>
    public readonly record struct StreamSpec(string Name, byte[] Content);

    /// <summary>
    /// Creates a compound file whose directory lists the given streams, with their content. Streams shorter than 4096 bytes
    /// go in the mini stream, the others in regular sectors.
    /// </summary>
    /// <remarks>
    /// Sector order: the regular streams, then the mini stream, the mini FAT, the directory, the DIFAT sectors and the FAT
    /// sectors. With one regular stream of n sectors and no other stream, the directory is sector n and the FAT is sector n + 1.
    /// </remarks>
    /// <param name="sectorSize">512 (version 3) or 4096 (version 4).</param>
    /// <param name="interleave">True to alternate the sectors of the regular streams, so no chain is contiguous.</param>
    /// <param name="streams">The streams, in directory order.</param>
    public static byte[] CreateWithStreams(int sectorSize, bool interleave, params StreamSpec[] streams)
    {
        int entriesPerSector = sectorSize / 4;
        var sectors = new List<byte[]>();
        var fat = new List<uint>();
        var starts = new uint[streams.Length];
        var regular = Enumerable.Range(0, streams.Length).Where(i => streams[i].Content.Length >= 4096).ToList();

        // Regular streams: reserve their sectors first (round-robin when interleaved), then fill them.
        var assigned = regular.ToDictionary(i => i, _ => new List<uint>());
        int rounds = regular.Count == 0 ? 0 : regular.Max(i => SectorsFor(streams[i].Content.Length, sectorSize));
        uint next = 0;
        if (interleave)
        {
            for (int round = 0; round < rounds; round++)
            {
                foreach (int i in regular.Where(i => SectorsFor(streams[i].Content.Length, sectorSize) > round))
                {
                    assigned[i].Add(next++);
                }
            }
        }
        else
        {
            foreach (int i in regular)
            {
                for (int round = 0; round < SectorsFor(streams[i].Content.Length, sectorSize); round++)
                {
                    assigned[i].Add(next++);
                }
            }
        }

        for (uint sector = 0; sector < next; sector++)
        {
            sectors.Add(new byte[sectorSize]);
            fat.Add(Free);
        }

        foreach (int i in regular)
        {
            starts[i] = assigned[i][0];
            for (int k = 0; k < assigned[i].Count; k++)
            {
                uint sector = assigned[i][k];
                int length = Math.Min(sectorSize, streams[i].Content.Length - (k * sectorSize));
                Array.Copy(streams[i].Content, k * sectorSize, sectors[(int)sector], 0, length);
                fat[(int)sector] = k == assigned[i].Count - 1 ? EndOfChain : assigned[i][k + 1];
            }
        }

        uint AddChain(byte[] data)
        {
            if (data.Length == 0)
            {
                return EndOfChain;
            }

            uint start = (uint)sectors.Count;
            int count = SectorsFor(data.Length, sectorSize);
            for (int k = 0; k < count; k++)
            {
                var sector = new byte[sectorSize];
                Array.Copy(data, k * sectorSize, sector, 0, Math.Min(sectorSize, data.Length - (k * sectorSize)));
                sectors.Add(sector);
                fat.Add(k == count - 1 ? EndOfChain : start + (uint)k + 1);
            }

            return start;
        }

        // Small streams: 64-byte mini sectors chained by the mini FAT.
        var miniStream = new List<byte>();
        var miniFat = new List<uint>();
        for (int i = 0; i < streams.Length; i++)
        {
            if (streams[i].Content.Length >= 4096)
            {
                continue;
            }

            int miniCount = SectorsFor(streams[i].Content.Length, 64);
            starts[i] = miniCount == 0 ? EndOfChain : (uint)miniFat.Count;
            for (int k = 0; k < miniCount; k++)
            {
                var miniSector = new byte[64];
                Array.Copy(streams[i].Content, k * 64, miniSector, 0, Math.Min(64, streams[i].Content.Length - (k * 64)));
                miniStream.AddRange(miniSector);
                miniFat.Add(k == miniCount - 1 ? EndOfChain : (uint)miniFat.Count + 1);
            }
        }

        uint miniStreamStart = AddChain([.. miniStream]);
        byte[] miniFatBytes = new byte[miniFat.Count * 4];
        for (int k = 0; k < miniFat.Count; k++)
        {
            BitConverter.GetBytes(miniFat[k]).CopyTo(miniFatBytes, k * 4);
        }

        uint miniFatStart = AddChain(miniFatBytes);

        byte[] directory = new byte[Math.Max(1, SectorsFor((streams.Length + 1) * 128, sectorSize)) * sectorSize];
        WriteFullEntry(directory, 0, "Root Entry", 5, miniStreamStart, miniStream.Count);
        for (int i = 0; i < streams.Length; i++)
        {
            WriteFullEntry(directory, (i + 1) * 128, streams[i].Name, 2, starts[i], streams[i].Content.Length);
        }

        uint directoryStart = AddChain(directory);

        // FAT and DIFAT sectors describe themselves too, so their number is found by iterating.
        int dataSectors = sectors.Count;
        int fatCount = 1;
        int difatCount = 0;
        while (true)
        {
            int needed = (int)Math.Ceiling((dataSectors + difatCount + fatCount) / (double)entriesPerSector);
            int difatNeeded = needed > 109 ? (int)Math.Ceiling((needed - 109) / (double)(entriesPerSector - 1)) : 0;
            if (needed == fatCount && difatNeeded == difatCount)
            {
                break;
            }

            fatCount = needed;
            difatCount = difatNeeded;
        }

        for (int k = 0; k < difatCount; k++)
        {
            fat.Add(DifatSector);
        }

        for (int k = 0; k < fatCount; k++)
        {
            fat.Add(FatSector);
        }

        while (fat.Count < fatCount * entriesPerSector)
        {
            fat.Add(Free);
        }

        var fatSectorIds = Enumerable.Range(0, fatCount).Select(k => (uint)(dataSectors + difatCount + k)).ToList();
        for (int k = 0; k < difatCount; k++)
        {
            var difat = new byte[sectorSize];
            for (int slot = 0; slot < entriesPerSector - 1; slot++)
            {
                int fatIndex = 109 + (k * (entriesPerSector - 1)) + slot;
                uint value = fatIndex < fatSectorIds.Count ? fatSectorIds[fatIndex] : Free;
                BitConverter.GetBytes(value).CopyTo(difat, slot * 4);
            }

            uint nextDifat = k == difatCount - 1 ? EndOfChain : (uint)(dataSectors + k + 1);
            BitConverter.GetBytes(nextDifat).CopyTo(difat, (entriesPerSector - 1) * 4);
            sectors.Add(difat);
        }

        for (int k = 0; k < fatCount; k++)
        {
            var fatSector = new byte[sectorSize];
            for (int slot = 0; slot < entriesPerSector; slot++)
            {
                BitConverter.GetBytes(fat[(k * entriesPerSector) + slot]).CopyTo(fatSector, slot * 4);
            }

            sectors.Add(fatSector);
        }

        var header = new byte[sectorSize];
        byte[] signature = [0xD0, 0xCF, 0x11, 0xE0, 0xA1, 0xB1, 0x1A, 0xE1];
        signature.CopyTo(header, 0);
        BitConverter.GetBytes((ushort)0x003E).CopyTo(header, 0x18);
        BitConverter.GetBytes((ushort)(sectorSize == 512 ? 3 : 4)).CopyTo(header, 0x1A);
        BitConverter.GetBytes((ushort)0xFFFE).CopyTo(header, 0x1C);
        BitConverter.GetBytes((ushort)(sectorSize == 512 ? 9 : 12)).CopyTo(header, 0x1E);
        BitConverter.GetBytes((ushort)6).CopyTo(header, 0x20);
        BitConverter.GetBytes((uint)fatCount).CopyTo(header, 0x2C);
        BitConverter.GetBytes(directoryStart).CopyTo(header, 0x30);
        BitConverter.GetBytes(4096u).CopyTo(header, 0x38);
        BitConverter.GetBytes(miniFatStart).CopyTo(header, 0x3C);
        BitConverter.GetBytes((uint)SectorsFor(miniFatBytes.Length, sectorSize)).CopyTo(header, 0x40);
        BitConverter.GetBytes(difatCount == 0 ? EndOfChain : (uint)dataSectors).CopyTo(header, 0x44);
        BitConverter.GetBytes((uint)difatCount).CopyTo(header, 0x48);
        for (int slot = 0; slot < 109; slot++)
        {
            uint value = slot < fatSectorIds.Count ? fatSectorIds[slot] : Free;
            BitConverter.GetBytes(value).CopyTo(header, 0x4C + (slot * 4));
        }

        using var file = new MemoryStream();
        file.Write(header);
        foreach (byte[] sector in sectors)
        {
            file.Write(sector);
        }

        return file.ToArray();
    }

    private static int SectorsFor(int size, int sectorSize) => (size + sectorSize - 1) / sectorSize;

    private static void WriteFullEntry(byte[] directory, int offset, string name, byte objectType, uint startSector, long size)
    {
        WriteEntry(directory, offset, name, objectType);
        BitConverter.GetBytes(startSector).CopyTo(directory, offset + 0x74);
        BitConverter.GetBytes((ulong)size).CopyTo(directory, offset + 0x78);
    }

    private static void WriteEntry(byte[] file, int offset, string name, byte objectType)
    {
        byte[] encoded = Encoding.Unicode.GetBytes(name);
        encoded.CopyTo(file, offset);
        BitConverter.GetBytes((ushort)(encoded.Length + 2)).CopyTo(file, offset + 64);
        file[offset + 66] = objectType;
    }
}
