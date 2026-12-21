using System.Buffers.Binary;
using System.Text;
using Veil.Core.Model;
using Veil.Core.Restoration;
using Xunit;

namespace Veil.Core.Tests.Restoration;

public sealed class RecoveryKeyCipherTests
{
    private static byte[] Encrypt(RecoveryKey key, string? password = null) =>
        RecoveryKeyCipher.Encrypt(key, password ?? RecoveryTestData.Password, RecoveryTestData.FastIterations);

    [Fact]
    public void Decrypt_AfterEncrypt_GivesTheSameKey()
    {
        RecoveryKey key = RecoveryTestData.Key();

        RecoveryKeyOpenResult result = RecoveryKeyCipher.Decrypt(Encrypt(key), RecoveryTestData.Password);

        Assert.True(result.IsSuccess);
        RecoveryKey opened = result.Key!;
        Assert.Equal(key.Id, opened.Id);
        Assert.Equal(key.CreatedAt, opened.CreatedAt);
        Assert.Equal(key.SourceFileNames, opened.SourceFileNames);
        Assert.Equal(key.Entries.OrderBy(pair => pair.Key, StringComparer.Ordinal), opened.Entries.OrderBy(pair => pair.Key, StringComparer.Ordinal));
        Assert.Equal(new OriginalCell(OriginalCellKind.Date, "36692.75"), opened.Entries["[NGÀY_SINH_001]"].Cell);
        Assert.Null(opened.Entries["[SĐT_001]"].Cell);
    }

    [Fact]
    public void Decrypt_KeyWithoutEntries_RoundTrips()
    {
        var key = new RecoveryKey(Guid.NewGuid(), RecoveryTestData.CreatedAt, [], new Dictionary<string, RecoveryEntry>());

        RecoveryKeyOpenResult result = RecoveryKeyCipher.Decrypt(Encrypt(key), RecoveryTestData.Password);

        Assert.True(result.IsSuccess);
        Assert.Empty(result.Key!.Entries);
    }

    [Fact]
    public void Decrypt_VietnameseAndSymbolsInValuesAndPassword_RoundTrip()
    {
        var key = new RecoveryKey(
            Guid.NewGuid(),
            RecoveryTestData.CreatedAt,
            ["Báo cáo tháng 12 (bản cuối).docx"],
            new Dictionary<string, RecoveryEntry> { ["[HỌ_TÊN_001]"] = new("Nguyễn Thị Hồng Nhung \"Nhung\" <đ>") });

        RecoveryKeyOpenResult result = RecoveryKeyCipher.Decrypt(Encrypt(key, "mật khẩu: ✓ ‘ký tự lạ’"), "mật khẩu: ✓ ‘ký tự lạ’");

        Assert.True(result.IsSuccess);
        Assert.Equal("Nguyễn Thị Hồng Nhung \"Nhung\" <đ>", result.Key!.Entries["[HỌ_TÊN_001]"].Original);
        Assert.Equal(["Báo cáo tháng 12 (bản cuối).docx"], result.Key.SourceFileNames);
    }

    [Fact]
    public void Decrypt_WrongPassword_ReturnsWrongPassword()
    {
        byte[] content = Encrypt(RecoveryTestData.Key());

        RecoveryKeyOpenResult result = RecoveryKeyCipher.Decrypt(content, RecoveryTestData.Password + "x");

        Assert.False(result.IsSuccess);
        Assert.Null(result.Key);
        Assert.Equal(RecoveryKeyErrorCode.WrongPassword, result.Error);
    }

    [Fact]
    public void Decrypt_EmptyPassword_ReturnsInvalidPassword()
    {
        byte[] content = Encrypt(RecoveryTestData.Key());

        Assert.Equal(RecoveryKeyErrorCode.InvalidPassword, RecoveryKeyCipher.Decrypt(content, string.Empty).Error);
    }

    [Fact]
    public void Encrypt_EmptyPassword_Throws()
    {
        Assert.Throws<ArgumentException>(() => RecoveryKeyCipher.Encrypt(RecoveryTestData.Key(), string.Empty));
    }

    [Theory]
    [InlineData(10)]
    [InlineData(26)]
    [InlineData(34)]
    [InlineData(39)]
    [InlineData(43)]
    [InlineData(59)]
    public void Decrypt_AnyChangedByteOfTheHeader_IsRefused(int offset)
    {
        byte[] content = Encrypt(RecoveryTestData.Key());
        content[offset] ^= 0x01;

        RecoveryKeyOpenResult result = RecoveryKeyCipher.Decrypt(content, RecoveryTestData.Password);

        Assert.False(result.IsSuccess);
        Assert.NotNull(result.Error);
    }

    [Fact]
    public void Decrypt_ChangedIdInTheHeader_ReturnsWrongPassword()
    {
        byte[] content = Encrypt(RecoveryTestData.Key());
        content[12] ^= 0xFF;

        Assert.Equal(RecoveryKeyErrorCode.WrongPassword, RecoveryKeyCipher.Decrypt(content, RecoveryTestData.Password).Error);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(5)]
    [InlineData(-1)]
    public void Decrypt_ChangedByteOfTheCiphertextOrTag_ReturnsWrongPassword(int fromEnd)
    {
        byte[] content = Encrypt(RecoveryTestData.Key());
        int index = fromEnd >= 0 ? RecoveryKeyCipher.HeaderSize + fromEnd : content.Length + fromEnd;
        content[index] ^= 0x80;

        Assert.Equal(RecoveryKeyErrorCode.WrongPassword, RecoveryKeyCipher.Decrypt(content, RecoveryTestData.Password).Error);
    }

    [Fact]
    public void Decrypt_FileCutShort_ReturnsCorrupted()
    {
        byte[] content = Encrypt(RecoveryTestData.Key());

        Assert.Equal(RecoveryKeyErrorCode.Corrupted, RecoveryKeyCipher.Decrypt(content[..(RecoveryKeyCipher.HeaderSize - 1)], RecoveryTestData.Password).Error);
        Assert.Equal(RecoveryKeyErrorCode.Corrupted, RecoveryKeyCipher.Decrypt(content[..RecoveryKeyCipher.HeaderSize], RecoveryTestData.Password).Error);
        Assert.Equal(RecoveryKeyErrorCode.WrongPassword, RecoveryKeyCipher.Decrypt(content[..^1], RecoveryTestData.Password).Error);
        Assert.Equal(RecoveryKeyErrorCode.Corrupted, RecoveryKeyCipher.Decrypt([], RecoveryTestData.Password).Error);
    }

    [Fact]
    public void Decrypt_NotAKeyFile_ReturnsCorrupted()
    {
        byte[] content = Encoding.UTF8.GetBytes(new string('x', 300));

        Assert.Equal(RecoveryKeyErrorCode.Corrupted, RecoveryKeyCipher.Decrypt(content, RecoveryTestData.Password).Error);
    }

    [Fact]
    public void Decrypt_NewerFormatVersion_ReturnsNewerVersion()
    {
        byte[] content = Encrypt(RecoveryTestData.Key());
        BinaryPrimitives.WriteUInt16LittleEndian(content.AsSpan(8), 2);

        Assert.Equal(RecoveryKeyErrorCode.NewerVersion, RecoveryKeyCipher.Decrypt(content, RecoveryTestData.Password).Error);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-5)]
    [InlineData(RecoveryKeyCipher.MaxIterations + 1)]
    public void Decrypt_IterationCountOutOfRange_ReturnsCorruptedWithoutDeriving(int iterations)
    {
        byte[] content = Encrypt(RecoveryTestData.Key());
        BinaryPrimitives.WriteInt32LittleEndian(content.AsSpan(39), iterations);

        Assert.Equal(RecoveryKeyErrorCode.Corrupted, RecoveryKeyCipher.Decrypt(content, RecoveryTestData.Password).Error);
    }

    [Fact]
    public void Decrypt_CodeCountThatDoesNotMatchThePayload_IsRefused()
    {
        byte[] content = Encrypt(RecoveryTestData.Key());
        BinaryPrimitives.WriteInt32LittleEndian(content.AsSpan(34), 99);

        // The header is authenticated, so a changed count can never reach the check of the payload.
        Assert.Equal(RecoveryKeyErrorCode.WrongPassword, RecoveryKeyCipher.Decrypt(content, RecoveryTestData.Password).Error);
    }

    [Fact]
    public void Encrypt_TheSameKeyTwice_GivesDifferentBytes()
    {
        RecoveryKey key = RecoveryTestData.Key();

        byte[] first = Encrypt(key);
        byte[] second = Encrypt(key);

        Assert.NotEqual(first, second);
        Assert.NotEqual(first.AsSpan(43, 16).ToArray(), second.AsSpan(43, 16).ToArray());
        Assert.NotEqual(first.AsSpan(59, 12).ToArray(), second.AsSpan(59, 12).ToArray());
    }

    [Fact]
    public void Encrypt_Output_HoldsNoValueNorFileNameInPlainText()
    {
        byte[] content = Encrypt(RecoveryTestData.Key());

        string raw = Encoding.UTF8.GetString(content) + Encoding.Latin1.GetString(content);

        Assert.DoesNotContain("0912", raw, StringComparison.Ordinal);
        Assert.DoesNotContain("nguyen.van.a", raw, StringComparison.Ordinal);
        Assert.DoesNotContain("khach-hang", raw, StringComparison.Ordinal);
        Assert.DoesNotContain("SĐT", raw, StringComparison.Ordinal);
    }

    [Fact]
    public void TryReadHeader_ValidFile_GivesTheHeaderWithoutThePassword()
    {
        RecoveryKey key = RecoveryTestData.Key();
        byte[] content = Encrypt(key);

        RecoveryKeyErrorCode? error = RecoveryKeyCipher.TryReadHeader(content, out RecoveryKeyHeader? header);

        Assert.Null(error);
        Assert.Equal(new RecoveryKeyHeader(1, key.Id, key.CreatedAt, 4, RecoveryTestData.FastIterations), header);
        Assert.Equal(71, RecoveryKeyCipher.HeaderSize);
    }

    [Fact]
    public void TryReadHeader_CreatedAtWithAnOffset_IsStoredAsUtc()
    {
        var local = new DateTimeOffset(2026, 12, 21, 15, 30, 0, TimeSpan.FromHours(7));
        RecoveryKey key = RecoveryTestData.Key(createdAt: local);

        RecoveryKeyCipher.TryReadHeader(Encrypt(key), out RecoveryKeyHeader? header);

        Assert.Equal(local, header!.CreatedAt);
        Assert.Equal(TimeSpan.Zero, header.CreatedAt.Offset);
    }

    [Fact]
    public void TryReadHeader_BadMagicOrTooShort_ReturnsCorrupted()
    {
        byte[] content = Encrypt(RecoveryTestData.Key());
        byte[] badMagic = [.. content];
        badMagic[0] = (byte)'X';

        Assert.Equal(RecoveryKeyErrorCode.Corrupted, RecoveryKeyCipher.TryReadHeader(badMagic, out RecoveryKeyHeader? header));
        Assert.Null(header);
        Assert.Equal(RecoveryKeyErrorCode.Corrupted, RecoveryKeyCipher.TryReadHeader(content.AsSpan(0, 20), out _));
    }

    [Fact]
    public void Encrypt_WithTheDefaultIterations_StoresTheOwaspCountInTheHeader()
    {
        byte[] content = RecoveryKeyCipher.Encrypt(RecoveryTestData.Key(), RecoveryTestData.Password);

        RecoveryKeyCipher.TryReadHeader(content, out RecoveryKeyHeader? header);

        Assert.Equal(600_000, header!.Iterations);
        Assert.Equal(RecoveryKeyCipher.DefaultIterations, header.Iterations);
        Assert.True(RecoveryKeyCipher.Decrypt(content, RecoveryTestData.Password).IsSuccess);
    }

    [Fact]
    public void Decrypt_NullArguments_Throw()
    {
        Assert.Throws<ArgumentNullException>(() => RecoveryKeyCipher.Decrypt(null!, RecoveryTestData.Password));
        Assert.Throws<ArgumentNullException>(() => RecoveryKeyCipher.Decrypt([], null!));
        Assert.Throws<ArgumentNullException>(() => RecoveryKeyCipher.Encrypt(null!, RecoveryTestData.Password));
    }
}
