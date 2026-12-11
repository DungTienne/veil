using System.Text;
using Veil.Core.Documents.Xlsx;
using Xunit;
using static Veil.Core.Tests.Documents.Xlsx.CompoundFileTestBuilder;

namespace Veil.Core.Tests.Documents.Xls;

public sealed class CompoundFileReadStreamTests
{
    private const uint EndOfChain = 0xFFFFFFFE;

    private static byte[] Content(int length, int seed) =>
        [.. Enumerable.Range(0, length).Select(i => (byte)(((i * 31) + seed) % 251))];

    private static bool TryRead(byte[] file, string name, out byte[] content)
    {
        using var stream = new MemoryStream(file);
        return CompoundFile.TryReadStream(stream, name, out content);
    }

    [Theory]
    [InlineData(512, 4096)]
    [InlineData(512, 5000)]
    [InlineData(512, 70000)]
    [InlineData(4096, 4096)]
    [InlineData(4096, 9000)]
    [InlineData(4096, 100000)]
    public void TryReadStream_RegularStream_ReturnsItsContent(int sectorSize, int length)
    {
        byte[] expected = Content(length, 7);
        byte[] file = CreateWithStreams(sectorSize, interleave: false, new StreamSpec("Workbook", expected));

        bool found = TryRead(file, "Workbook", out byte[] content);

        Assert.True(found);
        Assert.Equal(expected, content);
    }

    [Theory]
    [InlineData(512, 1)]
    [InlineData(512, 63)]
    [InlineData(512, 64)]
    [InlineData(512, 700)]
    [InlineData(512, 4095)]
    [InlineData(4096, 100)]
    [InlineData(4096, 4095)]
    public void TryReadStream_MiniStream_ReturnsItsContent(int sectorSize, int length)
    {
        byte[] expected = Content(length, 3);
        byte[] file = CreateWithStreams(sectorSize, interleave: false, new StreamSpec("Book", expected));

        bool found = TryRead(file, "Book", out byte[] content);

        Assert.True(found);
        Assert.Equal(expected, content);
    }

    [Theory]
    [InlineData(512)]
    [InlineData(4096)]
    public void TryReadStream_RegularAndMiniStreamsTogether_ReturnsEachContent(int sectorSize)
    {
        byte[] small1 = Content(150, 1);
        byte[] big = Content(12000, 2);
        byte[] small2 = Content(3000, 3);
        byte[] file = CreateWithStreams(
            sectorSize, interleave: false, new StreamSpec("Small1", small1), new StreamSpec("Big", big), new StreamSpec("Small2", small2));

        Assert.True(TryRead(file, "Small1", out byte[] first));
        Assert.True(TryRead(file, "Big", out byte[] second));
        Assert.True(TryRead(file, "Small2", out byte[] third));

        Assert.Equal(small1, first);
        Assert.Equal(big, second);
        Assert.Equal(small2, third);
    }

    [Theory]
    [InlineData(512)]
    [InlineData(4096)]
    public void TryReadStream_InterleavedSectors_ReturnsEachContent(int sectorSize)
    {
        byte[] first = Content(20000, 11);
        byte[] second = Content(15000, 12);
        byte[] file = CreateWithStreams(sectorSize, interleave: true, new StreamSpec("First", first), new StreamSpec("Second", second));

        Assert.True(TryRead(file, "First", out byte[] firstContent));
        Assert.True(TryRead(file, "Second", out byte[] secondContent));

        Assert.Equal(first, firstContent);
        Assert.Equal(second, secondContent);
    }

    [Fact]
    public void TryReadStream_EmptyStream_ReturnsEmptyContent()
    {
        byte[] file = CreateWithStreams(512, interleave: false, new StreamSpec("Empty", []));

        bool found = TryRead(file, "Empty", out byte[] content);

        Assert.True(found);
        Assert.Empty(content);
    }

    [Fact]
    public void TryReadStream_FatSectorsListedInDifat_ReturnsContent()
    {
        // 109 FAT sectors of 128 entries address 13,952 sectors; more than that needs the DIFAT chain.
        byte[] expected = Content(14500 * 512, 5);
        byte[] file = CreateWithStreams(512, interleave: false, new StreamSpec("Workbook", expected));
        Assert.True(BitConverter.ToUInt32(file, 0x48) > 0, "The sample must use a DIFAT sector.");

        bool found = TryRead(file, "Workbook", out byte[] content);

        Assert.True(found);
        Assert.Equal(expected, content);
    }

    [Fact]
    public void TryReadStream_StreamPositionedInTheMiddle_ReadsFromTheStart()
    {
        byte[] expected = Content(5000, 9);
        using var stream = new MemoryStream(CreateWithStreams(512, interleave: false, new StreamSpec("Workbook", expected))) { Position = 300 };

        bool found = CompoundFile.TryReadStream(stream, "Workbook", out byte[] content);

        Assert.True(found);
        Assert.Equal(expected, content);
    }

    [Fact]
    public void TryReadStream_VersionThreeSizeWithGarbageInTheHighHalf_IgnoresTheHighHalf()
    {
        byte[] expected = Content(5000, 4);
        byte[] file = CreateWithStreams(512, interleave: false, new StreamSpec("Workbook", expected));

        // Ten sectors of stream, then the directory (sector 10); the stream entry is the second entry.
        int sizeOffset = ((10 + 1) * 512) + 128 + 0x78;
        BitConverter.GetBytes(0xDEADBEEFu).CopyTo(file, sizeOffset + 4);

        bool found = TryRead(file, "Workbook", out byte[] content);

        Assert.True(found);
        Assert.Equal(expected, content);
    }

    [Fact]
    public void TryReadStream_NameNotInDirectory_ReturnsFalse()
    {
        byte[] file = CreateWithStreams(512, interleave: false, new StreamSpec("Workbook", Content(100, 1)));

        bool found = TryRead(file, "Book", out byte[] content);

        Assert.False(found);
        Assert.Empty(content);
    }

    [Fact]
    public void TryReadStream_NameWithOtherCase_ReturnsFalse()
    {
        byte[] file = CreateWithStreams(512, interleave: false, new StreamSpec("Workbook", Content(100, 1)));

        Assert.False(TryRead(file, "workbook", out _));
    }

    [Fact]
    public void TryReadStream_ChainThatLoopsBack_ReturnsFalse()
    {
        byte[] file = CreateWithStreams(512, interleave: false, new StreamSpec("Workbook", Content(5000, 1)));

        // Sectors 0-9 hold the stream, 10 the directory, 11 the FAT. Sector 4 points back to sector 2.
        int fatOffset = (11 + 1) * 512;
        BitConverter.GetBytes(2u).CopyTo(file, fatOffset + (4 * 4));

        Assert.False(TryRead(file, "Workbook", out _));
    }

    [Fact]
    public void TryReadStream_ChainThatEndsTooSoon_ReturnsFalse()
    {
        byte[] file = CreateWithStreams(512, interleave: false, new StreamSpec("Workbook", Content(5000, 1)));

        int fatOffset = (11 + 1) * 512;
        BitConverter.GetBytes(EndOfChain).CopyTo(file, fatOffset + (4 * 4));

        Assert.False(TryRead(file, "Workbook", out _));
    }

    [Fact]
    public void TryReadStream_ChainPointingPastTheFile_ReturnsFalse()
    {
        byte[] file = CreateWithStreams(512, interleave: false, new StreamSpec("Workbook", Content(5000, 1)));

        int fatOffset = (11 + 1) * 512;
        BitConverter.GetBytes(5000u).CopyTo(file, fatOffset + (4 * 4));

        Assert.False(TryRead(file, "Workbook", out _));
    }

    [Theory]
    [InlineData(100000u)]
    [InlineData(0xFFFFFFFFu)]
    public void TryReadStream_DeclaredSizeBeyondTheFile_ReturnsFalse(uint declaredSize)
    {
        byte[] file = CreateWithStreams(512, interleave: false, new StreamSpec("Workbook", Content(5000, 1)));

        int sizeOffset = ((10 + 1) * 512) + 128 + 0x78;
        BitConverter.GetBytes(declaredSize).CopyTo(file, sizeOffset);

        Assert.False(TryRead(file, "Workbook", out _));
    }

    [Fact]
    public void TryReadStream_DeclaredSizeOfAMiniStreamBeyondTheMiniStream_ReturnsFalse()
    {
        byte[] file = CreateWithStreams(512, interleave: false, new StreamSpec("Book", Content(100, 1)));

        // The mini stream is sector 0, the mini FAT 1 and the directory 2; the stream entry is the second entry.
        int sizeOffset = ((2 + 1) * 512) + 128 + 0x78;
        BitConverter.GetBytes(4000u).CopyTo(file, sizeOffset);

        Assert.False(TryRead(file, "Book", out _));
    }

    [Fact]
    public void TryReadStream_MiniChainThatLoopsBack_ReturnsFalse()
    {
        byte[] file = CreateWithStreams(512, interleave: false, new StreamSpec("Book", Content(200, 1)));

        // Mini FAT is sector 1: the 4 mini sectors of the stream are 0..3; mini sector 2 points back to mini sector 1.
        int miniFatOffset = (1 + 1) * 512;
        BitConverter.GetBytes(1u).CopyTo(file, miniFatOffset + (2 * 4));

        Assert.False(TryRead(file, "Book", out _));
    }

    [Fact]
    public void TryReadStream_TruncatedFile_ReturnsFalse()
    {
        byte[] file = CreateWithStreams(512, interleave: false, new StreamSpec("Workbook", Content(5000, 1)));

        Assert.False(TryRead(file[..(file.Length - 700)], "Workbook", out _));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(10)]
    [InlineData(511)]
    [InlineData(1000)]
    public void TryReadStream_FileCutShort_ReturnsFalse(int length)
    {
        byte[] file = CreateWithStreams(512, interleave: false, new StreamSpec("Workbook", Content(5000, 1)));

        Assert.False(TryRead(file[..Math.Min(length, file.Length)], "Workbook", out _));
    }

    [Fact]
    public void TryReadStream_NotACompoundFile_ReturnsFalse()
    {
        byte[] junk = Encoding.ASCII.GetBytes(new string('x', 2000));

        Assert.False(TryRead(junk, "Workbook", out _));
    }

    [Fact]
    public void TryReadStream_InvalidSectorShift_ReturnsFalse()
    {
        byte[] file = CreateWithStreams(512, interleave: false, new StreamSpec("Workbook", Content(5000, 1)));
        BitConverter.GetBytes((ushort)10).CopyTo(file, 0x1E);

        Assert.False(TryRead(file, "Workbook", out _));
    }

    [Fact]
    public void TryReadStream_AbsurdFatSectorCount_ReturnsFalse()
    {
        byte[] file = CreateWithStreams(512, interleave: false, new StreamSpec("Workbook", Content(5000, 1)));
        BitConverter.GetBytes(0xFFFFFFF0u).CopyTo(file, 0x2C);

        Assert.False(TryRead(file, "Workbook", out _));
    }

    [Fact]
    public void TryReadStream_DirectoryThatLoopsBack_ReturnsFalse()
    {
        byte[] file = CreateWithStreams(512, interleave: false, new StreamSpec("Workbook", Content(5000, 1)));

        // The directory (sector 10) is a chain of one sector; make it point to itself.
        int fatOffset = (11 + 1) * 512;
        BitConverter.GetBytes(10u).CopyTo(file, fatOffset + (10 * 4));

        Assert.False(TryRead(file, "Workbook", out _));
    }

    [Fact]
    public void TryReadStream_NullArguments_Throw()
    {
        using var stream = new MemoryStream();

        Assert.Throws<ArgumentNullException>(() => CompoundFile.TryReadStream(null!, "Workbook", out _));
        Assert.Throws<ArgumentException>(() => CompoundFile.TryReadStream(stream, string.Empty, out _));
    }

    [Fact]
    public void HasEntry_StorageOrStream_FindsBoth()
    {
        byte[] file = Create("_VBA_PROJECT_CUR");
        using var stream = new MemoryStream(file);

        Assert.True(CompoundFile.HasEntry(stream, "_VBA_PROJECT_CUR"));
        Assert.False(CompoundFile.HasEntry(stream, "Other"));
    }

    [Fact]
    public void TryReadStream_WorkbookStreamOfBasicXls_StartsWithABiff8Bof()
    {
        using FileStream file = XlsFixtures.Open("basic.xls");

        bool found = CompoundFile.TryReadStream(file, "Workbook", out byte[] content);

        Assert.True(found);
        Assert.True(content.Length > 4096, "The workbook stream is read from regular sectors.");
        Assert.Equal(0x0809, BitConverter.ToUInt16(content, 0));
        Assert.Equal(0x0600, BitConverter.ToUInt16(content, 4));
    }

    [Fact]
    public void TryReadStream_SummaryInformationOfBasicXls_ReturnsAPropertySet()
    {
        using FileStream file = XlsFixtures.Open("basic.xls");

        bool found = CompoundFile.TryReadStream(file, "\u0005SummaryInformation", out byte[] content);

        Assert.True(found);
        Assert.Equal(4096, content.Length);

        // A property set starts with the byte-order mark 0xFFFE.
        Assert.Equal(0xFFFE, BitConverter.ToUInt16(content, 0));
    }

    [Fact]
    public void TryReadStream_Excel95Fixture_HasABookStreamAndNoWorkbookStream()
    {
        using FileStream file = XlsFixtures.Open("excel95.xls");

        Assert.False(CompoundFile.TryReadStream(file, "Workbook", out _));
        Assert.True(CompoundFile.TryReadStream(file, "Book", out byte[] content));
        Assert.Equal(0x0809, BitConverter.ToUInt16(content, 0));
        Assert.Equal(0x0500, BitConverter.ToUInt16(content, 4));
    }

    [Fact]
    public void HasAnyStream_FileWithStreams_IsTrue()
    {
        using var stream = new MemoryStream(Create("WordDocument"));

        Assert.True(CompoundFile.HasAnyStream(stream));
    }

    [Fact]
    public void HasAnyStream_FileWithoutStreams_IsFalse()
    {
        using var stream = new MemoryStream(Create());

        Assert.False(CompoundFile.HasAnyStream(stream));
    }

    [Fact]
    public void HasAnyStream_DamagedOrTruncatedFile_IsFalse()
    {
        byte[] valid = Create("Workbook");

        Assert.False(CompoundFile.HasAnyStream(new MemoryStream(valid[..700])));
        Assert.False(CompoundFile.HasAnyStream(new MemoryStream(new byte[2000])));
        Assert.Throws<ArgumentNullException>(() => CompoundFile.HasAnyStream(null!));
    }
}
