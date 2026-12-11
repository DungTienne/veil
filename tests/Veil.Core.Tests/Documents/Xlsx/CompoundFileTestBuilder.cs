using System.Text;

namespace Veil.Core.Tests.Documents.Xlsx;

/// <summary>Builds a tiny OLE compound file (512-byte sectors) whose directory lists the given stream names and nothing else.</summary>
internal static class CompoundFileTestBuilder
{
    private const int SectorSize = 512;
    private const uint EndOfChain = 0xFFFFFFFE;
    private const uint FatSector = 0xFFFFFFFD;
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

    private static void WriteEntry(byte[] file, int offset, string name, byte objectType)
    {
        byte[] encoded = Encoding.Unicode.GetBytes(name);
        encoded.CopyTo(file, offset);
        BitConverter.GetBytes((ushort)(encoded.Length + 2)).CopyTo(file, offset + 64);
        file[offset + 66] = objectType;
    }
}
