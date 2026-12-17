using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Veil.Core.Model;
using Veil.Core.Profiles;
using Xunit;

namespace Veil.Core.Tests.Profiles;

public sealed class ProfileStoreTests : ProfileFolderTestBase
{
    private const string DefaultName = "Mặc định";

    private readonly CapturingLogger<ProfileStore> _logger = new();
    private readonly ProfileStore _store;

    public ProfileStoreTests()
    {
        _store = new ProfileStore(ProfilesFolder, DefaultName, _logger);
    }

    private string ProfilesFolder => Path.Combine(Root, "profiles");

    private static Profile CreateProfile(string name, string keyword = "alpha") => new(
        name,
        [
            // Every built-in kind is present, so loading the profile does not upgrade it; the keyword rule is always the last one.
            .. DefaultProfile.Create(name).Rules,
            new KeywordRule("k", "Keywords", true, new RedactionOptions(RedactionMethod.MaskAll), [keyword], false, true),
        ],
        [new AllowlistEntry("1900 1234", "Hotline")]);

    private static string ReadSha256(string path) => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path)));

    private async Task SaveNewAsync(string name, string keyword = "alpha")
    {
        var result = await _store.SaveAsync(CreateProfile(name, keyword), null, Token);
        Assert.True(result.IsSuccess);
    }

    private string WriteFile(string fileName, string content)
    {
        Directory.CreateDirectory(ProfilesFolder);
        var path = Path.Combine(ProfilesFolder, fileName);
        File.WriteAllText(path, content);
        return path;
    }

    private static string SerializedWithVersion(string name, int version) =>
        JsonSerializer.Serialize(CreateProfile(name) with { SchemaVersion = version }, ProfileJsonContext.Default.Profile);

    [Fact]
    public void Constructor_InvalidArguments_Throw()
    {
        Assert.Throws<ArgumentNullException>(() => new ProfileStore(null!, "x"));
        Assert.Throws<ArgumentException>(() => new ProfileStore(" ", "x"));
        Assert.Throws<ArgumentNullException>(() => new ProfileStore("folder", null!));
        Assert.Throws<ArgumentException>(() => new ProfileStore("folder", ""));
    }

    [Fact]
    public async Task PublicMethods_NullArguments_ThrowAsync()
    {
        await Assert.ThrowsAsync<ArgumentNullException>(() => _store.LoadAsync(null!, Token));
        await Assert.ThrowsAsync<ArgumentNullException>(() => _store.SaveAsync(null!, null, Token));
        await Assert.ThrowsAsync<ArgumentNullException>(() => _store.DeleteAsync(null!, Token));
        await Assert.ThrowsAsync<ArgumentException>(() => _store.ImportAsync(" ", Token));
        await Assert.ThrowsAsync<ArgumentNullException>(() => _store.ExportAsync(null!, "x.json", Token));
        await Assert.ThrowsAsync<ArgumentException>(() => _store.ExportAsync("x", "", Token));
    }

    // ----- Save / load / list -----

    [Fact]
    public async Task SaveAsync_ThenLoadAsync_RoundTripsProfileAsync()
    {
        var saved = CreateProfile("Hồ sơ A");

        var result = await _store.SaveAsync(saved, null, Token);
        var loaded = await _store.LoadAsync("Hồ sơ A", Token);

        Assert.True(result.IsSuccess);
        Assert.Equal("Hồ sơ A", result.Name);
        Assert.True(loaded.IsSuccess);
        Assert.Equivalent(saved, loaded.Profile, strict: true);
    }

    [Fact]
    public async Task SaveAsync_VietnameseProfile_WritesReadableTextWithoutEscapesAsync()
    {
        await SaveNewAsync("Hồ sơ A");

        var text = await File.ReadAllTextAsync(Path.Combine(ProfilesFolder, "Hồ sơ A.json"), Token);

        Assert.Contains("SĐT", text, StringComparison.Ordinal);
        Assert.Contains("Hồ sơ A", text, StringComparison.Ordinal);
        Assert.DoesNotContain("\\u", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task LoadAsync_FileWithEscapedUnicode_StillReadsAsync()
    {
        var json = JsonSerializer.Serialize(DefaultProfile.Create("Hồ sơ"), ProfileJsonContext.Default.Profile);
        WriteFile("escaped.json", json.Replace("Hồ sơ", "H\\u1ED3 s\\u01A1", StringComparison.Ordinal));

        var loaded = await _store.LoadAsync("Hồ sơ", Token);

        Assert.True(loaded.IsSuccess);
        Assert.Equal("Hồ sơ", loaded.Profile!.Name);
    }

    [Fact]
    public async Task LoadAsync_IsCaseInsensitiveAsync()
    {
        await SaveNewAsync("Hồ Sơ A");

        var loaded = await _store.LoadAsync("hồ sơ a", Token);

        Assert.Equal("Hồ Sơ A", loaded.Profile?.Name);
    }

    [Fact]
    public async Task LoadAsync_UnknownName_ReturnsNotFoundAsync()
    {
        var loaded = await _store.LoadAsync("nope", Token);

        Assert.False(loaded.IsSuccess);
        Assert.Null(loaded.Profile);
        Assert.Equal(ProfileErrorCode.NotFound, loaded.Error);
    }

    [Fact]
    public async Task LoadAsync_DamagedFileWithMatchingFileName_ReturnsCorruptedAsync()
    {
        WriteFile("Broken.json", "{ not json");

        var loaded = await _store.LoadAsync("Broken", Token);

        Assert.Equal(ProfileErrorCode.Corrupted, loaded.Error);
    }

    [Fact]
    public async Task LoadAsync_FileFromNewerVersion_ReturnsNewerVersionAsync()
    {
        WriteFile("Future.json", SerializedWithVersion("Future", 2));

        var loaded = await _store.LoadAsync("Future", Token);

        Assert.Equal(ProfileErrorCode.NewerVersion, loaded.Error);
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("{\"name\": \"\", \"rules\": [], \"allowlist\": []}")]
    [InlineData("{\"name\": \"x\", \"allowlist\": []}")]
    [InlineData("{\"name\": \"x\", \"rules\": []}")]
    [InlineData("{\"name\": \"x\", \"rules\": [{\"type\": \"nonsense\"}], \"allowlist\": []}")]
    [InlineData("{\"name\": \"x\", \"rules\": 5, \"allowlist\": []}")]
    public async Task ListAsync_FileWithoutRequiredParts_IsReportedAsCorruptedAsync(string content)
    {
        WriteFile("odd.json", content);

        var list = await _store.ListAsync(Token);

        Assert.Empty(list.Names);
        Assert.Equal(new BrokenProfileFile("odd.json", ProfileErrorCode.Corrupted), Assert.Single(list.Broken));
    }

    [Fact]
    public async Task ListAsync_MissingFolder_ReturnsEmptyAsync()
    {
        var list = await _store.ListAsync(Token);

        Assert.Empty(list.Names);
        Assert.Empty(list.Broken);
    }

    [Fact]
    public async Task ListAsync_MixedFolder_ReturnsSortedNamesAndBrokenFilesAsync()
    {
        await SaveNewAsync("beta");
        await SaveNewAsync("Alpha");
        await SaveNewAsync("gamma");
        WriteFile("broken.json", "{ nope");
        WriteFile("notes.txt", "not a profile");
        WriteFile("~veil-leftover.tmp", "temporary");

        var list = await _store.ListAsync(Token);

        Assert.Equal(["Alpha", "beta", "gamma"], list.Names);
        Assert.Equal(new BrokenProfileFile("broken.json", ProfileErrorCode.Corrupted), Assert.Single(list.Broken));
        Assert.Contains(_logger.Entries, entry => entry.Level == LogLevel.Warning && entry.Message.Contains("broken.json", StringComparison.Ordinal));
    }

    [Fact]
    public async Task ListAsync_NewerVersionFile_IsBrokenWithNewerVersionCodeAsync()
    {
        WriteFile("future.json", SerializedWithVersion("Future", 9));

        var list = await _store.ListAsync(Token);

        Assert.Equal(new BrokenProfileFile("future.json", ProfileErrorCode.NewerVersion), Assert.Single(list.Broken));
    }

    [Fact]
    public async Task ListAsync_TwoFilesWithSameName_ListsNameOnceAsync()
    {
        await SaveNewAsync("Copy me");
        File.Copy(Path.Combine(ProfilesFolder, "Copy me.json"), Path.Combine(ProfilesFolder, "Copy me - copy.json"));

        var list = await _store.ListAsync(Token);

        Assert.Equal(["Copy me"], list.Names);
        Assert.Empty(list.Broken);
    }

    [Fact]
    public async Task LoadAsync_FileWithByteOrderMark_ReadsAsync()
    {
        Directory.CreateDirectory(ProfilesFolder);
        var bytes = JsonSerializer.SerializeToUtf8Bytes(DefaultProfile.Create("Bom"), ProfileJsonContext.Default.Profile);
        await File.WriteAllBytesAsync(Path.Combine(ProfilesFolder, "bom.json"), [0xEF, 0xBB, 0xBF, .. bytes], Token);

        var loaded = await _store.LoadAsync("Bom", Token);

        Assert.True(loaded.IsSuccess);
    }

    // ----- Save rules -----

    [Fact]
    public async Task SaveAsync_ExistingProfileWithSameName_OverwritesInPlaceAsync()
    {
        await SaveNewAsync("A", "old");

        var result = await _store.SaveAsync(CreateProfile("A", "new"), "A", Token);

        Assert.True(result.IsSuccess);
        Assert.Equal(["A.json"], FileNames(ProfilesFolder));
        var keyword = Assert.IsType<KeywordRule>((await _store.LoadAsync("A", Token)).Profile!.Rules[^1]);
        Assert.Equal(["new"], keyword.Values);
    }

    [Fact]
    public async Task SaveAsync_Rename_RemovesOldFileAsync()
    {
        await SaveNewAsync("Old name");

        var result = await _store.SaveAsync(CreateProfile("New name"), "Old name", Token);

        Assert.Equal("New name", result.Name);
        Assert.Equal(["New name.json"], FileNames(ProfilesFolder));
        Assert.Equal(ProfileErrorCode.NotFound, (await _store.LoadAsync("Old name", Token)).Error);
        Assert.True((await _store.LoadAsync("New name", Token)).IsSuccess);
    }

    [Fact]
    public async Task SaveAsync_RenameToNameOfAnotherProfile_ReturnsNameTakenAndChangesNothingAsync()
    {
        await SaveNewAsync("One");
        await SaveNewAsync("Two");

        var result = await _store.SaveAsync(CreateProfile("two"), "One", Token);

        Assert.Equal(ProfileErrorCode.NameTaken, result.Error);
        Assert.Null(result.Name);
        Assert.Equal(["One.json", "Two.json"], FileNames(ProfilesFolder));
    }

    [Fact]
    public async Task SaveAsync_RenameOnlyChangingCase_KeepsOneFileWithNewNameAsync()
    {
        await SaveNewAsync("abc");

        var result = await _store.SaveAsync(CreateProfile("ABC"), "abc", Token);

        Assert.True(result.IsSuccess);
        Assert.Single(FileNames(ProfilesFolder));
        Assert.Equal(["ABC"], (await _store.ListAsync(Token)).Names);
    }

    [Theory]
    [InlineData("A")]
    [InlineData("a")]
    public async Task SaveAsync_NewProfileWithUsedName_ReturnsNameTakenAsync(string name)
    {
        await SaveNewAsync("A", "original");

        var result = await _store.SaveAsync(CreateProfile(name, "other"), null, Token);

        Assert.Equal(ProfileErrorCode.NameTaken, result.Error);
        var keyword = Assert.IsType<KeywordRule>((await _store.LoadAsync("A", Token)).Profile!.Rules[^1]);
        Assert.Equal(["original"], keyword.Values);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("\t")]
    public async Task SaveAsync_BlankName_ReturnsInvalidNameAsync(string name)
    {
        var result = await _store.SaveAsync(CreateProfile(name), null, Token);

        Assert.Equal(ProfileErrorCode.InvalidName, result.Error);
        Assert.Empty(FileNames(ProfilesFolder));
    }

    [Fact]
    public async Task SaveAsync_NameWithSurroundingSpaces_IsTrimmedAsync()
    {
        var result = await _store.SaveAsync(CreateProfile("  Spaced  "), null, Token);

        Assert.Equal("Spaced", result.Name);
        Assert.Equal(["Spaced.json"], FileNames(ProfilesFolder));
        Assert.Equal("Spaced", (await _store.LoadAsync("Spaced", Token)).Profile?.Name);
    }

    [Fact]
    public async Task SaveAsync_OldSchemaVersion_IsWrittenWithCurrentVersionAsync()
    {
        await _store.SaveAsync(CreateProfile("Versioned") with { SchemaVersion = 0 }, null, Token);

        var loaded = await _store.LoadAsync("Versioned", Token);

        Assert.Equal(Profile.CurrentSchemaVersion, loaded.Profile?.SchemaVersion);
    }

    [Fact]
    public async Task SaveAsync_NamesThatSanitizeToSameFileName_BothKeptAndLoadedByNameAsync()
    {
        await SaveNewAsync("report?", "first");
        await SaveNewAsync("report*", "second");
        await SaveNewAsync("report:", "third");

        Assert.Equal(["report_ (2).json", "report_ (3).json", "report_.json"], FileNames(ProfilesFolder));
        Assert.Equal(["report*", "report:", "report?"], (await _store.ListAsync(Token)).Names);
        foreach (var (name, keyword) in new[] { ("report?", "first"), ("report*", "second"), ("report:", "third") })
        {
            var rule = Assert.IsType<KeywordRule>((await _store.LoadAsync(name, Token)).Profile!.Rules[^1]);
            Assert.Equal([keyword], rule.Values);
        }
    }

    [Fact]
    public async Task SaveAsync_RenameKeepingSameSanitizedFileName_ReusesTheFileAsync()
    {
        await SaveNewAsync("data?");

        await _store.SaveAsync(CreateProfile("data*"), "data?", Token);

        Assert.Equal(["data_.json"], FileNames(ProfilesFolder));
        Assert.Equal(["data*"], (await _store.ListAsync(Token)).Names);
    }

    [Theory]
    [InlineData("CON", "_CON.json")]
    [InlineData("nul", "_nul.json")]
    [InlineData("com1.txt", "_com1.txt.json")]
    [InlineData("trailing.", "trailing.json")]
    [InlineData("...", "profile.json")]
    [InlineData("a/b\\c", "a_b_c.json")]
    public async Task SaveAsync_AwkwardName_UsesSafeFileNameAsync(string name, string expectedFileName)
    {
        await SaveNewAsync(name);

        Assert.Equal([expectedFileName], FileNames(ProfilesFolder));
        Assert.True((await _store.LoadAsync(name, Token)).IsSuccess);
    }

    [Fact]
    public async Task SaveAsync_VeryLongName_UsesShortFileNameAndKeepsFullNameAsync()
    {
        var name = new string('x', 300);
        await SaveNewAsync(name);

        Assert.True(FileNames(ProfilesFolder).Single().Length <= 110);
        Assert.Equal(name, (await _store.LoadAsync(name, Token)).Profile?.Name);
    }

    [Fact]
    public async Task SaveAsync_ManyInParallel_KeepsEveryProfileAndLeavesNoTemporaryFilesAsync()
    {
        var names = Enumerable.Range(1, 12).Select(number => "Profile " + number).ToArray();

        await Task.WhenAll(names.Select(name => _store.SaveAsync(CreateProfile(name), null, Token)));

        Assert.Equal(12, (await _store.ListAsync(Token)).Names.Count);
        Assert.DoesNotContain(FileNames(ProfilesFolder), file => file.EndsWith(".tmp", StringComparison.Ordinal));
    }

    [Fact]
    public async Task SaveAsync_Cancelled_LeavesFolderUntouchedAsync()
    {
        await SaveNewAsync("Keep");
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => _store.SaveAsync(CreateProfile("New"), null, cancelled.Token));

        Assert.Equal(["Keep.json"], FileNames(ProfilesFolder));
    }

    // ----- Delete -----

    [Fact]
    public async Task DeleteAsync_UnknownName_ReturnsNotFoundAsync()
    {
        var result = await _store.DeleteAsync("nope", Token);

        Assert.Equal(ProfileErrorCode.NotFound, result.Error);
    }

    [Fact]
    public async Task DeleteAsync_OneOfSeveral_RemovesOnlyThatProfileAsync()
    {
        await SaveNewAsync("One");
        await SaveNewAsync("Two");

        var result = await _store.DeleteAsync("one", Token);

        Assert.True(result.IsSuccess);
        Assert.Equal("One", result.Name);
        Assert.Equal(["Two"], (await _store.ListAsync(Token)).Names);
    }

    [Fact]
    public async Task DeleteAsync_LastProfile_RecreatesDefaultProfileAsync()
    {
        await SaveNewAsync("Only");

        await _store.DeleteAsync("Only", Token);

        var list = await _store.ListAsync(Token);
        Assert.Equal([DefaultName], list.Names);
        var loaded = await _store.LoadAsync(DefaultName, Token);
        Assert.Equivalent(DefaultProfile.Create(DefaultName), loaded.Profile, strict: true);
    }

    [Fact]
    public async Task DeleteAsync_LastUsableProfileWithBrokenFileLeft_RecreatesDefaultProfileAsync()
    {
        await SaveNewAsync("Only");
        WriteFile("broken.json", "{ nope");

        await _store.DeleteAsync("Only", Token);

        Assert.Equal([DefaultName], (await _store.ListAsync(Token)).Names);
    }

    // ----- Import -----

    [Fact]
    public async Task ImportAsync_NewName_SavesUnderSameNameAndOnlyReadsSourceAsync()
    {
        var source = Path.Combine(Root, "incoming.json");
        await File.WriteAllBytesAsync(source, JsonSerializer.SerializeToUtf8Bytes(CreateProfile("Imported"), ProfileJsonContext.Default.Profile), Token);
        var hashBefore = ReadSha256(source);

        var result = await _store.ImportAsync(source, Token);

        Assert.Equal("Imported", result.Name);
        Assert.True((await _store.LoadAsync("Imported", Token)).IsSuccess);
        Assert.Equal(hashBefore, ReadSha256(source));
    }

    [Fact]
    public async Task ImportAsync_NameAlreadyUsed_AddsNumberedSuffixAsync()
    {
        await SaveNewAsync("Shared");
        var source = Path.Combine(Root, "incoming.json");
        await _store.ExportAsync("Shared", source, Token);

        var second = await _store.ImportAsync(source, Token);
        var third = await _store.ImportAsync(source, Token);

        Assert.Equal("Shared (2)", second.Name);
        Assert.Equal("Shared (3)", third.Name);
        Assert.Equal(["Shared", "Shared (2)", "Shared (3)"], (await _store.ListAsync(Token)).Names);
        Assert.Equal("Shared (2)", (await _store.LoadAsync("Shared (2)", Token)).Profile?.Name);
    }

    [Fact]
    public async Task ImportAsync_NameDiffersOnlyByCase_AddsNumberedSuffixAsync()
    {
        await SaveNewAsync("shared");
        var source = Path.Combine(Root, "incoming.json");
        await File.WriteAllBytesAsync(source, JsonSerializer.SerializeToUtf8Bytes(CreateProfile("SHARED"), ProfileJsonContext.Default.Profile), Token);

        var result = await _store.ImportAsync(source, Token);

        Assert.Equal("SHARED (2)", result.Name);
    }

    [Fact]
    public async Task ImportAsync_NewerVersion_ReturnsNewerVersionAndSavesNothingAsync()
    {
        var source = Path.Combine(Root, "future.json");
        await File.WriteAllTextAsync(source, SerializedWithVersion("Future", 5), Token);

        var result = await _store.ImportAsync(source, Token);

        Assert.Equal(ProfileErrorCode.NewerVersion, result.Error);
        Assert.Empty((await _store.ListAsync(Token)).Names);
    }

    [Theory]
    [InlineData("{ not json")]
    [InlineData("")]
    [InlineData("{\"name\": \"  \", \"rules\": [], \"allowlist\": []}")]
    public async Task ImportAsync_CorruptFile_ReturnsCorruptedAndLogsFileNameOnlyAsync(string content)
    {
        var source = Path.Combine(Root, "bad.json");
        await File.WriteAllTextAsync(source, content, Token);

        var result = await _store.ImportAsync(source, Token);

        Assert.Equal(ProfileErrorCode.Corrupted, result.Error);
        Assert.Empty(FileNames(ProfilesFolder));
        Assert.Contains(_logger.Entries, entry => entry.Level == LogLevel.Warning && entry.Message.Contains("bad.json", StringComparison.Ordinal));
    }

    [Fact]
    public async Task ImportAsync_MissingFile_ReturnsNotFoundAsync()
    {
        var result = await _store.ImportAsync(Path.Combine(Root, "missing.json"), Token);

        Assert.Equal(ProfileErrorCode.NotFound, result.Error);
    }

    // ----- Export -----

    [Fact]
    public async Task ExportAsync_Profile_WritesReadableJsonThatCanBeImportedBackAsync()
    {
        await SaveNewAsync("Hồ sơ A");
        var destination = Path.Combine(Root, "out", "share.json");

        var result = await _store.ExportAsync("Hồ sơ A", destination, Token);

        Assert.True(result.IsSuccess);
        var text = await File.ReadAllTextAsync(destination, Token);
        Assert.Contains("SĐT", text, StringComparison.Ordinal);
        Assert.DoesNotContain("\\u", text, StringComparison.Ordinal);
        Assert.Equal(["share.json"], FileNames(Path.GetDirectoryName(destination)!));

        using var other = new ProfileStore(Path.Combine(Root, "other"), DefaultName);
        Assert.Equal("Hồ sơ A", (await other.ImportAsync(destination, Token)).Name);
    }

    [Fact]
    public async Task ExportAsync_ExistingDestination_IsReplacedAsync()
    {
        await SaveNewAsync("A");
        var destination = Path.Combine(Root, "share.json");
        await File.WriteAllTextAsync(destination, "old content", Token);

        await _store.ExportAsync("A", destination, Token);

        Assert.DoesNotContain("old content", await File.ReadAllTextAsync(destination, Token), StringComparison.Ordinal);
    }

    [Fact]
    public async Task ExportAsync_UnknownName_ReturnsNotFoundAndWritesNothingAsync()
    {
        var destination = Path.Combine(Root, "share.json");

        var result = await _store.ExportAsync("nope", destination, Token);

        Assert.Equal(ProfileErrorCode.NotFound, result.Error);
        Assert.False(File.Exists(destination));
    }

    [Fact]
    public async Task ExportAsync_DestinationCannotBeReplaced_ThrowsAndRemovesTemporaryFileAsync()
    {
        await SaveNewAsync("A");
        var destination = Path.Combine(Root, "occupied.json");
        Directory.CreateDirectory(destination);

        await Assert.ThrowsAnyAsync<Exception>(() => _store.ExportAsync("A", destination, Token));

        Assert.Empty(FileNames(Root));
    }

    // ----- Defaults -----

    [Fact]
    public async Task EnsureDefaultAsync_EmptyFolder_CreatesDefaultProfileAsync()
    {
        await _store.EnsureDefaultAsync(Token);

        Assert.Equal([DefaultName], (await _store.ListAsync(Token)).Names);
        Assert.Equal(["Mặc định.json"], FileNames(ProfilesFolder));
    }

    [Fact]
    public async Task EnsureDefaultAsync_ExistingUsableProfile_ChangesNothingAsync()
    {
        await SaveNewAsync("Mine");

        await _store.EnsureDefaultAsync(Token);

        Assert.Equal(["Mine"], (await _store.ListAsync(Token)).Names);
    }

    [Fact]
    public async Task EnsureDefaultAsync_OnlyBrokenFiles_CreatesDefaultAndKeepsBrokenFileAsync()
    {
        WriteFile("broken.json", "{ nope");

        await _store.EnsureDefaultAsync(Token);

        var list = await _store.ListAsync(Token);
        Assert.Equal([DefaultName], list.Names);
        Assert.Single(list.Broken);
    }

    [Fact]
    public async Task EnsureDefaultAsync_BrokenFileHasDefaultFileName_DoesNotOverwriteItAsync()
    {
        var brokenPath = WriteFile("Mặc định.json", "{ nope");

        await _store.EnsureDefaultAsync(Token);

        Assert.Equal("{ nope", await File.ReadAllTextAsync(brokenPath, Token));
        Assert.Equal([DefaultName], (await _store.ListAsync(Token)).Names);
        Assert.Equal(["Mặc định (2).json", "Mặc định.json"], FileNames(ProfilesFolder));
    }

    [Fact]
    public async Task RestoreDefaultAsync_EditedDefault_IsOverwrittenAndOthersKeptAsync()
    {
        await SaveNewAsync("Mine");
        await _store.SaveAsync(new Profile(DefaultName, [], []), null, Token);

        var result = await _store.RestoreDefaultAsync(Token);

        Assert.Equal(DefaultName, result.Name);
        var loaded = await _store.LoadAsync(DefaultName, Token);
        Assert.Equivalent(DefaultProfile.Create(DefaultName), loaded.Profile, strict: true);
        Assert.Equal(["Mine", DefaultName], (await _store.ListAsync(Token)).Names);
        Assert.Equal(2, FileNames(ProfilesFolder).Length);
    }

    [Fact]
    public async Task RestoreDefaultAsync_NoDefaultYet_CreatesItAsync()
    {
        await SaveNewAsync("Mine");

        await _store.RestoreDefaultAsync(Token);

        Assert.Equal(2, (await _store.ListAsync(Token)).Names.Count);
        Assert.True((await _store.LoadAsync(DefaultName, Token)).IsSuccess);
    }

    [Fact]
    public async Task RestoreDefaultAsync_DamagedDefaultFile_IsReplacedWithValidProfileAsync()
    {
        WriteFile("Mặc định.json", "{ nope");

        await _store.RestoreDefaultAsync(Token);

        var list = await _store.ListAsync(Token);
        Assert.Equal([DefaultName], list.Names);
        Assert.Empty(list.Broken);
        Assert.Equal(["Mặc định.json"], FileNames(ProfilesFolder));
    }

    [Fact]
    public async Task RestoreDefaultAsync_DefaultFileFromNewerVersion_IsKeptAsync()
    {
        var path = WriteFile("Mặc định.json", SerializedWithVersion(DefaultName, 7));
        var hashBefore = ReadSha256(path);

        await _store.RestoreDefaultAsync(Token);

        Assert.Equal(hashBefore, ReadSha256(path));
        Assert.Equal([DefaultName], (await _store.ListAsync(Token)).Names);
        Assert.Equal(["Mặc định (2).json", "Mặc định.json"], FileNames(ProfilesFolder));
    }

    [Fact]
    public async Task Operations_Sequence_NeverLogProfileContentAsync()
    {
        await SaveNewAsync("Secret holder", "TOPSECRET-KEYWORD");
        await _store.SaveAsync(CreateProfile("Renamed", "TOPSECRET-KEYWORD"), "Secret holder", Token);
        await _store.ExportAsync("Renamed", Path.Combine(Root, "x.json"), Token);
        await _store.ImportAsync(Path.Combine(Root, "x.json"), Token);
        WriteFile("broken.json", "{ \"name\": \"TOPSECRET-KEYWORD\", ");
        await _store.ListAsync(Token);
        await _store.DeleteAsync("Renamed", Token);

        Assert.NotEmpty(_logger.Entries);
        Assert.DoesNotContain(_logger.Entries, entry => entry.Message.Contains("TOPSECRET", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Operations_Sequence_LeaveNoTemporaryFilesAsync()
    {
        await SaveNewAsync("A");
        await _store.SaveAsync(CreateProfile("B"), "A", Token);
        await _store.RestoreDefaultAsync(Token);
        await _store.ExportAsync("B", Path.Combine(ProfilesFolder, "..", "export.json"), Token);
        await _store.DeleteAsync("B", Token);

        Assert.DoesNotContain(FileNames(ProfilesFolder), file => file.StartsWith("~veil-", StringComparison.Ordinal));
        Assert.DoesNotContain(FileNames(Root), file => file.StartsWith("~veil-", StringComparison.Ordinal));
    }

    // A profile as version 0.1.0 wrote it: the four original built-in rules (phone switched off) and one custom rule.
    private static Profile Version010(string name) => new(
        name,
        [
            new BuiltInRule("builtin.phone", "Phone", false, new RedactionOptions(RedactionMethod.Remove), FindingKind.Phone),
            new BuiltInRule("builtin.email", "Email", true, new RedactionOptions(RedactionMethod.Pseudonym, "EMAIL"), FindingKind.Email),
            new BuiltInRule("builtin.citizen-id", "CitizenId", true, new RedactionOptions(RedactionMethod.MaskAll), FindingKind.CitizenId),
            new BuiltInRule("builtin.legacy-id", "LegacyId", true, new RedactionOptions(RedactionMethod.MaskAll), FindingKind.LegacyId),
            new KeywordRule("k", "Keywords", true, new RedactionOptions(RedactionMethod.MaskAll), ["alpha"], false, true),
        ],
        []);

    private string WriteVersion010(string name) =>
        WriteFile(name + ".json", JsonSerializer.Serialize(Version010(name), ProfileJsonContext.Default.Profile));

    [Fact]
    public async Task LoadAsync_ProfileFromVersion010_AddsTheNewKindsAndReportsTheCountAsync()
    {
        WriteVersion010("Old");

        var loaded = await _store.LoadAsync("Old", Token);

        Assert.True(loaded.IsSuccess);
        Assert.Equal(12, loaded.AddedBuiltInKinds);
        Assert.Equal(FindingKinds.BuiltInOrder, loaded.Profile!.Rules.OfType<BuiltInRule>().Select(rule => rule.Kind));
        Assert.Equal("k", loaded.Profile.Rules[^1].Id);
        Assert.All(loaded.Profile.Rules.OfType<BuiltInRule>().Where(rule => rule.Kind != FindingKind.Phone), rule => Assert.True(rule.Enabled));

        // The user's own choices are kept: phone stays off and keeps its method.
        var phone = loaded.Profile.Rules.OfType<BuiltInRule>().First(rule => rule.Kind == FindingKind.Phone);
        Assert.False(phone.Enabled);
        Assert.Equal(RedactionMethod.Remove, phone.Redaction.Method);
    }

    [Fact]
    public async Task LoadAsync_ProfileFromVersion010_WritesTheUpgradeBackAndReportsItOnlyOnceAsync()
    {
        var path = WriteVersion010("Old");

        var first = await _store.LoadAsync("Old", Token);
        var savedAfterFirst = ReadSha256(path);
        var second = await _store.LoadAsync("Old", Token);

        Assert.Equal(12, first.AddedBuiltInKinds);
        Assert.Equal(0, second.AddedBuiltInKinds);
        Assert.Equal(16, second.Profile!.Rules.OfType<BuiltInRule>().Count());
        Assert.Equal(savedAfterFirst, ReadSha256(path));
        Assert.Equal(["Old.json"], FileNames(ProfilesFolder));
        Assert.Equal(1, _logger.Entries.Count(entry => entry.Message.StartsWith("Saved profile file", StringComparison.Ordinal)));
    }

    [Fact]
    public async Task LoadAsync_UpToDateProfile_DoesNotRewriteTheFileAsync()
    {
        await SaveNewAsync("Full");
        var path = Path.Combine(ProfilesFolder, "Full.json");
        var before = ReadSha256(path);
        var savedBefore = _logger.Entries.Count(entry => entry.Message.StartsWith("Saved profile file", StringComparison.Ordinal));

        var loaded = await _store.LoadAsync("Full", Token);

        Assert.Equal(0, loaded.AddedBuiltInKinds);
        Assert.Equal(before, ReadSha256(path));
        Assert.Equal(savedBefore, _logger.Entries.Count(entry => entry.Message.StartsWith("Saved profile file", StringComparison.Ordinal)));
    }

    [Fact]
    public async Task LoadAsync_UpgradeCannotBeWritten_StillReturnsTheUpgradedProfileAsync()
    {
        var path = WriteVersion010("Old");
        File.SetAttributes(path, FileAttributes.ReadOnly);
        try
        {
            var loaded = await _store.LoadAsync("Old", Token);

            Assert.True(loaded.IsSuccess);
            Assert.Equal(12, loaded.AddedBuiltInKinds);
            Assert.Equal(16, loaded.Profile!.Rules.OfType<BuiltInRule>().Count());
            Assert.Contains(_logger.Entries, entry => entry.Level == LogLevel.Warning && entry.Message.Contains("could not be written back", StringComparison.Ordinal));
            Assert.DoesNotContain(FileNames(ProfilesFolder), file => file.StartsWith("~veil-", StringComparison.Ordinal));
        }
        finally
        {
            File.SetAttributes(path, FileAttributes.Normal);
        }
    }

    [Fact]
    public async Task ListAsync_ProfileFromVersion010_DoesNotRewriteTheFileAsync()
    {
        var path = WriteVersion010("Old");
        var before = ReadSha256(path);

        await _store.ListAsync(Token);
        await _store.EnsureDefaultAsync(Token);

        Assert.Equal(before, ReadSha256(path));
    }

    [Fact]
    public async Task ExportAsync_ProfileFromVersion010_WritesTheFileAsItIsAsync()
    {
        WriteVersion010("Old");
        var destination = Path.Combine(Root, "export.json");

        await _store.ExportAsync("Old", destination, Token);

        var exported = JsonSerializer.Deserialize(File.ReadAllText(destination), ProfileJsonContext.Default.Profile);
        Assert.Equal(5, exported!.Rules.Count);
    }

    [Fact]
    public async Task ImportAsync_ProfileFromVersion010_SavesTheUpgradedProfileAndReportsTheCountAsync()
    {
        var source = Path.Combine(Root, "old.json");
        File.WriteAllText(source, JsonSerializer.Serialize(Version010("Imported"), ProfileJsonContext.Default.Profile));
        var sourceHash = ReadSha256(source);

        var imported = await _store.ImportAsync(source, Token);

        Assert.True(imported.IsSuccess);
        Assert.Equal(12, imported.AddedBuiltInKinds);
        Assert.Equal(sourceHash, ReadSha256(source));
        var loaded = await _store.LoadAsync("Imported", Token);
        Assert.Equal(0, loaded.AddedBuiltInKinds);
        Assert.Equal(16, loaded.Profile!.Rules.OfType<BuiltInRule>().Count());
    }

    [Fact]
    public async Task ImportAsync_UpToDateProfile_ReportsNothingAddedAsync()
    {
        var source = Path.Combine(Root, "full.json");
        File.WriteAllText(source, JsonSerializer.Serialize(CreateProfile("Full"), ProfileJsonContext.Default.Profile));

        var imported = await _store.ImportAsync(source, Token);

        Assert.True(imported.IsSuccess);
        Assert.Equal(0, imported.AddedBuiltInKinds);
    }

    [Fact]
    public void Dispose_CanBeCalled()
    {
        _store.Dispose();
    }
}
