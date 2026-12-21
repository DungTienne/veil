using System.Text;
using Veil.Core.Restoration;
using Veil.Core.Tests.Profiles;
using Xunit;

namespace Veil.Core.Tests.Restoration;

public sealed class RecoveryKeyStoreTests : ProfileFolderTestBase
{
    private RecoveryKeyStore CreateStore(string? dataDirectory = null, CapturingLogger<RecoveryKeyStore>? logger = null) =>
        new(dataDirectory ?? Root, logger) { Iterations = RecoveryTestData.FastIterations };

    private string KeysFolder => Path.Combine(Root, "keys");

    private static string FileOf(string folder, RecoveryKey key) => Path.Combine(folder, key.Id.ToString("D") + ".veilkey");

    [Fact]
    public async Task SaveAsync_NewKey_WritesOneVeilkeyFileInTheKeysFolderAsync()
    {
        using RecoveryKeyStore store = CreateStore();
        RecoveryKey key = RecoveryTestData.Key();

        RecoveryKeyOperationResult result = await store.SaveAsync(key, RecoveryTestData.Password, Token);

        Assert.True(result.IsSuccess);
        Assert.Equal(key.Id, result.Id);
        Assert.Equal([key.Id.ToString("D") + ".veilkey"], FileNames(KeysFolder));
        Assert.Equal(KeysFolder, store.Folder);
    }

    [Fact]
    public async Task SaveAsync_EmptyPassword_ReturnsInvalidPasswordAndWritesNothingAsync()
    {
        using RecoveryKeyStore store = CreateStore();

        RecoveryKeyOperationResult result = await store.SaveAsync(RecoveryTestData.Key(), string.Empty, Token);

        Assert.Equal(RecoveryKeyErrorCode.InvalidPassword, result.Error);
        Assert.False(Directory.Exists(KeysFolder));
    }

    [Fact]
    public async Task SaveAsync_SameKeyAgain_ReplacesItsFileAndLeavesNoTemporaryFileAsync()
    {
        using RecoveryKeyStore store = CreateStore();
        RecoveryKey key = RecoveryTestData.Key();

        await store.SaveAsync(key, RecoveryTestData.Password, Token);
        await store.SaveAsync(key, "mật khẩu mới", Token);

        Assert.Single(FileNames(KeysFolder));
        Assert.Equal(RecoveryKeyErrorCode.WrongPassword, (await store.OpenAsync(key.Id, RecoveryTestData.Password, Token)).Error);
        Assert.True((await store.OpenAsync(key.Id, "mật khẩu mới", Token)).IsSuccess);
    }

    [Fact]
    public async Task SaveAsync_Cancelled_LeavesNoFileBehindAsync()
    {
        using RecoveryKeyStore store = CreateStore();
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => store.SaveAsync(RecoveryTestData.Key(), RecoveryTestData.Password, cancelled.Token));

        Assert.Empty(FileNames(KeysFolder));
    }

    [Fact]
    public async Task SaveAsync_FolderCannotBeCreated_ReturnsIoErrorAsync()
    {
        // A file where the data folder should be.
        string blocker = Path.Combine(Root, "blocker");
        await File.WriteAllTextAsync(blocker, "x", Token);
        using RecoveryKeyStore store = CreateStore(blocker);

        RecoveryKeyOperationResult result = await store.SaveAsync(RecoveryTestData.Key(), RecoveryTestData.Password, Token);

        Assert.Equal(RecoveryKeyErrorCode.IoError, result.Error);
    }

    [Fact]
    public async Task OpenAsync_SavedKey_ReturnsItAsync()
    {
        using RecoveryKeyStore store = CreateStore();
        RecoveryKey key = RecoveryTestData.Key();
        await store.SaveAsync(key, RecoveryTestData.Password, Token);

        RecoveryKeyOpenResult result = await store.OpenAsync(key.Id, RecoveryTestData.Password, Token);

        Assert.True(result.IsSuccess);
        Assert.Equal(key.SourceFileNames, result.Key!.SourceFileNames);
        Assert.Equal("0912 345 678", result.Key.Entries["[SĐT_001]"].Original);
    }

    [Fact]
    public async Task OpenAsync_WrongPassword_ReturnsWrongPasswordAsync()
    {
        using RecoveryKeyStore store = CreateStore();
        RecoveryKey key = RecoveryTestData.Key();
        await store.SaveAsync(key, RecoveryTestData.Password, Token);

        RecoveryKeyOpenResult result = await store.OpenAsync(key.Id, "sai", Token);

        Assert.Equal(RecoveryKeyErrorCode.WrongPassword, result.Error);
    }

    [Fact]
    public async Task OpenAsync_UnknownId_ReturnsNotFoundAsync()
    {
        using RecoveryKeyStore store = CreateStore();

        RecoveryKeyOpenResult result = await store.OpenAsync(Guid.NewGuid(), RecoveryTestData.Password, Token);

        Assert.Equal(RecoveryKeyErrorCode.NotFound, result.Error);
    }

    [Fact]
    public async Task OpenAsync_FileChangedOnDisk_ReturnsWrongPasswordAsync()
    {
        using RecoveryKeyStore store = CreateStore();
        RecoveryKey key = RecoveryTestData.Key();
        await store.SaveAsync(key, RecoveryTestData.Password, Token);
        string path = FileOf(KeysFolder, key);
        byte[] content = await File.ReadAllBytesAsync(path, Token);
        content[^20] ^= 0x10;
        await File.WriteAllBytesAsync(path, content, Token);

        RecoveryKeyOpenResult result = await store.OpenAsync(key.Id, RecoveryTestData.Password, Token);

        Assert.Equal(RecoveryKeyErrorCode.WrongPassword, result.Error);
    }

    [Fact]
    public async Task ListAsync_NoFolder_ReturnsNothingAsync()
    {
        using RecoveryKeyStore store = CreateStore();

        RecoveryKeyListResult list = await store.ListAsync(Token);

        Assert.Empty(list.Keys);
        Assert.Empty(list.Broken);
    }

    [Fact]
    public async Task ListAsync_SavedKeys_ShowsIdDateAndCodeCountNewestFirstWithoutAPasswordAsync()
    {
        using RecoveryKeyStore store = CreateStore();
        RecoveryKey older = RecoveryTestData.Key(createdAt: RecoveryTestData.CreatedAt);
        RecoveryKey newer = RecoveryTestData.Key(createdAt: RecoveryTestData.CreatedAt.AddDays(3)) with
        {
            Entries = new Dictionary<string, RecoveryEntry> { ["[SĐT_001]"] = new("0912345678") },
        };
        await store.SaveAsync(older, "mật khẩu một", Token);
        await store.SaveAsync(newer, "mật khẩu hai", Token);

        RecoveryKeyListResult list = await store.ListAsync(Token);

        Assert.Equal(
            [new RecoveryKeyInfo(newer.Id, newer.CreatedAt, 1), new RecoveryKeyInfo(older.Id, older.CreatedAt, 4)],
            list.Keys);
        Assert.Empty(list.Broken);
    }

    [Fact]
    public async Task ListAsync_BrokenFiles_AreFlaggedAndTheGoodKeysStillListedAsync()
    {
        using RecoveryKeyStore store = CreateStore();
        RecoveryKey key = RecoveryTestData.Key();
        await store.SaveAsync(key, RecoveryTestData.Password, Token);
        await File.WriteAllTextAsync(Path.Combine(KeysFolder, "junk.veilkey"), "not a key at all, just some text that is long enough to have a header size", Token);
        await File.WriteAllBytesAsync(Path.Combine(KeysFolder, "short.veilkey"), [1, 2, 3], Token);
        await File.WriteAllTextAsync(Path.Combine(KeysFolder, "notes.txt"), "ignored", Token);

        RecoveryKeyListResult list = await store.ListAsync(Token);

        Assert.Equal([key.Id], list.Keys.Select(info => info.Id));
        Assert.Equal(
            [new BrokenRecoveryKeyFile("junk.veilkey", RecoveryKeyErrorCode.Corrupted), new BrokenRecoveryKeyFile("short.veilkey", RecoveryKeyErrorCode.Corrupted)],
            list.Broken);
    }

    [Fact]
    public async Task ListAsync_KeyFromANewerVersion_IsFlaggedAsync()
    {
        using RecoveryKeyStore store = CreateStore();
        RecoveryKey key = RecoveryTestData.Key();
        await store.SaveAsync(key, RecoveryTestData.Password, Token);
        string path = FileOf(KeysFolder, key);
        byte[] content = await File.ReadAllBytesAsync(path, Token);
        content[8] = 9;
        await File.WriteAllBytesAsync(path, content, Token);

        RecoveryKeyListResult list = await store.ListAsync(Token);

        Assert.Empty(list.Keys);
        Assert.Equal([new BrokenRecoveryKeyFile(Path.GetFileName(path), RecoveryKeyErrorCode.NewerVersion)], list.Broken);
    }

    [Fact]
    public async Task ListAsync_CopiedFileWithTheSameId_ListsTheKeyOnceAsync()
    {
        using RecoveryKeyStore store = CreateStore();
        RecoveryKey key = RecoveryTestData.Key();
        await store.SaveAsync(key, RecoveryTestData.Password, Token);
        File.Copy(FileOf(KeysFolder, key), Path.Combine(KeysFolder, "copy of key.veilkey"));

        RecoveryKeyListResult list = await store.ListAsync(Token);

        Assert.Single(list.Keys);
        Assert.Empty(list.Broken);
    }

    [Fact]
    public async Task DeleteAsync_SavedKey_RemovesItsFileAsync()
    {
        using RecoveryKeyStore store = CreateStore();
        RecoveryKey key = RecoveryTestData.Key();
        await store.SaveAsync(key, RecoveryTestData.Password, Token);

        RecoveryKeyOperationResult result = await store.DeleteAsync(key.Id, Token);

        Assert.True(result.IsSuccess);
        Assert.Empty(FileNames(KeysFolder));
        Assert.Equal(RecoveryKeyErrorCode.NotFound, (await store.OpenAsync(key.Id, RecoveryTestData.Password, Token)).Error);
    }

    [Fact]
    public async Task DeleteAsync_UnknownId_ReturnsNotFoundAsync()
    {
        using RecoveryKeyStore store = CreateStore();

        RecoveryKeyOperationResult result = await store.DeleteAsync(Guid.NewGuid(), Token);

        Assert.Equal(RecoveryKeyErrorCode.NotFound, result.Error);
    }

    [Fact]
    public async Task ExportAsync_ThenImportOnAnotherStore_BringsTheKeyOverAsync()
    {
        using RecoveryKeyStore source = CreateStore(Path.Combine(Root, "machine-a"));
        using RecoveryKeyStore target = CreateStore(Path.Combine(Root, "machine-b"));
        RecoveryKey key = RecoveryTestData.Key();
        await source.SaveAsync(key, RecoveryTestData.Password, Token);
        string exported = Path.Combine(Root, "out", "backup.veilkey");

        RecoveryKeyOperationResult export = await source.ExportAsync(key.Id, exported, Token);
        RecoveryKeyOperationResult import = await target.ImportAsync(exported, Token);

        Assert.True(export.IsSuccess);
        Assert.True(import.IsSuccess);
        Assert.Equal(key.Id, import.Id);
        Assert.Equal(await File.ReadAllBytesAsync(FileOf(Path.Combine(Root, "machine-a", "keys"), key), Token), await File.ReadAllBytesAsync(exported, Token));
        RecoveryKeyOpenResult opened = await target.OpenAsync(key.Id, RecoveryTestData.Password, Token);
        Assert.True(opened.IsSuccess);
        Assert.Equal("nguyen.van.a@example.com", opened.Key!.Entries["[EMAIL_001]"].Original);
    }

    [Fact]
    public async Task ExportAsync_DestinationExists_ReturnsDestinationExistsAndKeepsTheFileAsync()
    {
        using RecoveryKeyStore store = CreateStore();
        RecoveryKey key = RecoveryTestData.Key();
        await store.SaveAsync(key, RecoveryTestData.Password, Token);
        string destination = Path.Combine(Root, "backup.veilkey");
        await File.WriteAllTextAsync(destination, "precious", Token);

        RecoveryKeyOperationResult result = await store.ExportAsync(key.Id, destination, Token);

        Assert.Equal(RecoveryKeyErrorCode.DestinationExists, result.Error);
        Assert.Equal("precious", await File.ReadAllTextAsync(destination, Token));
    }

    [Fact]
    public async Task ExportAsync_UnknownId_ReturnsNotFoundAsync()
    {
        using RecoveryKeyStore store = CreateStore();
        string destination = Path.Combine(Root, "backup.veilkey");

        RecoveryKeyOperationResult result = await store.ExportAsync(Guid.NewGuid(), destination, Token);

        Assert.Equal(RecoveryKeyErrorCode.NotFound, result.Error);
        Assert.False(File.Exists(destination));
    }

    [Fact]
    public async Task ImportAsync_KeyAlreadyInTheStore_ReturnsAlreadyExistsAndChangesNothingAsync()
    {
        using RecoveryKeyStore store = CreateStore();
        RecoveryKey key = RecoveryTestData.Key();
        await store.SaveAsync(key, RecoveryTestData.Password, Token);
        string path = FileOf(KeysFolder, key);
        byte[] before = await File.ReadAllBytesAsync(path, Token);
        string copy = Path.Combine(Root, "copy.veilkey");
        await File.WriteAllBytesAsync(copy, RecoveryKeyCipher.Encrypt(key, "mật khẩu khác", RecoveryTestData.FastIterations), Token);

        RecoveryKeyOperationResult result = await store.ImportAsync(copy, Token);

        Assert.Equal(RecoveryKeyErrorCode.AlreadyExists, result.Error);
        Assert.Equal(key.Id, result.Id);
        Assert.Equal(before, await File.ReadAllBytesAsync(path, Token));
        Assert.Single(FileNames(KeysFolder));
    }

    [Fact]
    public async Task ImportAsync_FileThatIsNotAKey_ReturnsCorruptedAndCopiesNothingAsync()
    {
        using RecoveryKeyStore store = CreateStore();
        string path = Path.Combine(Root, "not-a-key.veilkey");
        await File.WriteAllBytesAsync(path, Encoding.UTF8.GetBytes(new string('z', 200)), Token);

        RecoveryKeyOperationResult result = await store.ImportAsync(path, Token);

        Assert.Equal(RecoveryKeyErrorCode.Corrupted, result.Error);
        Assert.False(Directory.Exists(KeysFolder));
    }

    [Fact]
    public async Task ImportAsync_HeaderOnlyFile_ReturnsCorruptedAsync()
    {
        using RecoveryKeyStore store = CreateStore();
        string path = Path.Combine(Root, "cut.veilkey");
        byte[] content = RecoveryKeyCipher.Encrypt(RecoveryTestData.Key(), RecoveryTestData.Password, RecoveryTestData.FastIterations);
        await File.WriteAllBytesAsync(path, content[..RecoveryKeyCipher.HeaderSize], Token);

        Assert.Equal(RecoveryKeyErrorCode.Corrupted, (await store.ImportAsync(path, Token)).Error);
    }

    [Fact]
    public async Task ImportAsync_MissingFile_ReturnsNotFoundAsync()
    {
        using RecoveryKeyStore store = CreateStore();

        RecoveryKeyOperationResult result = await store.ImportAsync(Path.Combine(Root, "missing.veilkey"), Token);

        Assert.Equal(RecoveryKeyErrorCode.NotFound, result.Error);
    }

    [Fact]
    public async Task ImportAsync_KeyFromANewerVersion_ReturnsNewerVersionAsync()
    {
        using RecoveryKeyStore store = CreateStore();
        string path = Path.Combine(Root, "future.veilkey");
        byte[] content = RecoveryKeyCipher.Encrypt(RecoveryTestData.Key(), RecoveryTestData.Password, RecoveryTestData.FastIterations);
        content[8] = 2;
        await File.WriteAllBytesAsync(path, content, Token);

        Assert.Equal(RecoveryKeyErrorCode.NewerVersion, (await store.ImportAsync(path, Token)).Error);
    }

    [Fact]
    public async Task ImportAsync_LeavesTheSourceFileUntouchedAsync()
    {
        using RecoveryKeyStore store = CreateStore();
        string path = Path.Combine(Root, "in.veilkey");
        byte[] content = RecoveryKeyCipher.Encrypt(RecoveryTestData.Key(), RecoveryTestData.Password, RecoveryTestData.FastIterations);
        await File.WriteAllBytesAsync(path, content, Token);

        await store.ImportAsync(path, Token);

        Assert.Equal(content, await File.ReadAllBytesAsync(path, Token));
    }

    [Fact]
    public async Task Operations_LogOnlyIdsCountsAndCodesAsync()
    {
        var logger = new CapturingLogger<RecoveryKeyStore>();
        using RecoveryKeyStore store = CreateStore(logger: logger);
        RecoveryKey key = RecoveryTestData.Key();
        await store.SaveAsync(key, RecoveryTestData.Password, Token);
        await store.OpenAsync(key.Id, "sai mật khẩu", Token);
        await store.OpenAsync(key.Id, RecoveryTestData.Password, Token);
        await store.ExportAsync(key.Id, Path.Combine(Root, "e.veilkey"), Token);
        await store.ExportAsync(key.Id, Path.Combine(Root, "e.veilkey"), Token);
        await store.DeleteAsync(key.Id, Token);

        string log = string.Join("\n", logger.Entries.Select(entry => entry.Message));

        Assert.NotEmpty(logger.Entries);
        Assert.Contains(key.Id.ToString(), log, StringComparison.Ordinal);
        foreach (string secret in new[] { RecoveryTestData.Password, "sai mật khẩu", "0912 345", "nguyen.van.a", "khach-hang", "bang-luong", "1234567890123" })
        {
            Assert.DoesNotContain(secret, log, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void Constructor_BlankDataDirectory_Throws()
    {
        Assert.Throws<ArgumentException>(() => new RecoveryKeyStore(" "));
    }
}
