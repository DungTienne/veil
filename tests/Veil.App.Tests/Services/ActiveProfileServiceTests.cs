using Microsoft.Extensions.Logging.Abstractions;
using Veil.App.Services;
using Veil.Core.Model;
using Veil.Core.Profiles;
using Xunit;

namespace Veil.App.Tests.Services;

public sealed class ActiveProfileServiceTests : IDisposable
{
    private const string DefaultName = "Mặc định";

    private readonly string _root = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "veil-active-" + Guid.NewGuid().ToString("N"))).FullName;
    private readonly List<IDisposable> _disposables = [];

    public void Dispose()
    {
        foreach (IDisposable disposable in _disposables)
        {
            disposable.Dispose();
        }

        Directory.Delete(_root, recursive: true);
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private sealed class Context(ActiveProfileService service, ProfileStore store, SettingsStore settings)
    {
        public ActiveProfileService Service { get; } = service;

        public ProfileStore Store { get; } = store;

        public SettingsStore Settings { get; } = settings;

        public List<ProfileChangedEventArgs> Changes { get; } = [];

        public int NamesChangedCount { get; set; }
    }

    private Context Create(string? folder = null, SynchronizationContext? uiContext = null)
    {
        string profiles = folder ?? Path.Combine(_root, "profiles-" + Guid.NewGuid().ToString("N"));
        var store = new ProfileStore(profiles, DefaultName);
        var settings = new SettingsStore(Path.Combine(_root, "settings-" + Guid.NewGuid().ToString("N") + ".json"));
        var settingsService = new SettingsService(settings, initial: null, NullLogger<SettingsService>.Instance, uiContext: null);
        var service = new ActiveProfileService(store, settingsService, NullLogger<ActiveProfileService>.Instance, uiContext);
        _disposables.Add(service);
        _disposables.Add(settingsService);
        _disposables.Add(store);
        _disposables.Add(settings);
        var context = new Context(service, store, settings);
        service.CurrentChanged += (_, e) => context.Changes.Add(e);
        service.NamesChanged += (_, _) => context.NamesChangedCount++;
        return context;
    }

    private static AllowlistEntry Entry(string value) => new(value);

    [Fact]
    public async Task Initialize_EmptyFolder_CreatesTheDefaultProfileAndUsesItAsync()
    {
        Context context = Create();

        await context.Service.InitializeAsync(Token);

        Assert.Equal(DefaultName, context.Service.Current.Name);
        Assert.Equal([DefaultName], context.Service.Names);
        Assert.Equal(ProfileChangeReason.Selected, Assert.Single(context.Changes).Reason);
        Assert.Equal(1, context.NamesChangedCount);
        Assert.True((await context.Store.LoadAsync(DefaultName, Token)).IsSuccess);
    }

    [Fact]
    public async Task Initialize_UsesTheLastProfileNameOfTheSettingsAsync()
    {
        Context context = Create();
        await context.Store.EnsureDefaultAsync(Token);
        await context.Store.SaveAsync(DefaultProfile.Create("Khác"), previousName: null, Token);
        await context.Settings.SaveAsync(AppSettings.Default with { LastProfileName = "khác" }, Token);

        await context.Service.InitializeAsync(Token);

        Assert.Equal("Khác", context.Service.Current.Name);
        Assert.Equal(["Khác", DefaultName], context.Service.Names);
    }

    [Fact]
    public async Task Initialize_CalledTwice_ReadsOnceAsync()
    {
        Context context = Create();

        await Task.WhenAll(context.Service.InitializeAsync(Token), context.Service.InitializeAsync(Token));
        await context.Service.InitializeAsync(Token);

        Assert.Single(context.Changes);
        Assert.Equal(1, context.NamesChangedCount);
    }

    [Fact]
    public async Task Initialize_FolderCannotBeUsed_FallsBackToTheBuiltInDefaultAsync()
    {
        Context context = Create(BlockedFolder());

        await context.Service.InitializeAsync(Token);

        Assert.Equal(DefaultName, context.Service.Current.Name);
        Assert.Equal(FindingKinds.BuiltInOrder.Count, context.Service.Current.Rules.Count);
    }

    [Fact]
    public async Task Select_RemembersTheChoiceAndRaisesSelectedAsync()
    {
        Context context = Create();
        await context.Service.InitializeAsync(Token);
        await context.Service.CreateAsync("Khác", Token);
        context.Changes.Clear();

        ProfileOperationResult result = await context.Service.SelectAsync(DefaultName, Token);

        Assert.True(result.IsSuccess);
        Assert.Equal(DefaultName, context.Service.Current.Name);
        ProfileChangedEventArgs change = Assert.Single(context.Changes);
        Assert.Equal((ProfileChangeReason.Selected, ProfileChangeOrigin.Editor), (change.Reason, change.Origin));
        Assert.Same(context.Service.Current, change.Profile);
        Assert.Equal(DefaultName, (await context.Settings.LoadAsync(Token)).LastProfileName);
    }

    [Fact]
    public async Task Select_SameProfile_RaisesNothingAsync()
    {
        Context context = Create();
        await context.Service.InitializeAsync(Token);
        context.Changes.Clear();

        ProfileOperationResult result = await context.Service.SelectAsync(DefaultName.ToUpperInvariant(), Token);

        Assert.True(result.IsSuccess);
        Assert.Empty(context.Changes);
    }

    [Fact]
    public async Task Select_UnknownProfile_ReturnsNotFoundAndKeepsTheCurrentAsync()
    {
        Context context = Create();
        await context.Service.InitializeAsync(Token);
        context.Changes.Clear();

        ProfileOperationResult result = await context.Service.SelectAsync("Không có", Token);

        Assert.Equal(ProfileErrorCode.NotFound, result.Error);
        Assert.Equal(DefaultName, context.Service.Current.Name);
        Assert.Empty(context.Changes);
        Assert.Null((await context.Settings.LoadAsync(Token)).LastProfileName);
    }

    [Fact]
    public async Task Update_SavesAtOnceAndRaisesEditedAsync()
    {
        Context context = Create();
        await context.Service.InitializeAsync(Token);
        context.Changes.Clear();

        ProfileOperationResult result = await context.Service.UpdateAsync(
            profile => profile with { Allowlist = [.. profile.Allowlist, Entry("1900 6868")] },
            Token);

        Assert.True(result.IsSuccess);
        Assert.Equal("1900 6868", Assert.Single(context.Service.Current.Allowlist).Value);
        ProfileChangedEventArgs change = Assert.Single(context.Changes);
        Assert.Equal((ProfileChangeReason.Edited, ProfileChangeOrigin.Editor), (change.Reason, change.Origin));
        Assert.Same(context.Service.Current, change.Profile);
        Assert.Equal("1900 6868", Assert.Single((await context.Store.LoadAsync(DefaultName, Token)).Profile!.Allowlist).Value);
    }

    [Fact]
    public async Task Update_ConcurrentUpdates_RunOneAtATimeAndNoneIsLostAsync()
    {
        Context context = Create();
        await context.Service.InitializeAsync(Token);

        Task<ProfileOperationResult>[] updates =
        [
            .. Enumerable.Range(1, 8).Select(number => context.Service.UpdateAsync(
                profile => profile with { Allowlist = [.. profile.Allowlist, Entry("v" + number)] },
                Token)),
        ];
        await Task.WhenAll(updates);

        Assert.All(updates, update => Assert.True(update.Result.IsSuccess));
        Assert.Equal(8, context.Service.Current.Allowlist.Count);
        Assert.Equal(8, (await context.Store.LoadAsync(DefaultName, Token)).Profile!.Allowlist.Count);
    }

    [Fact]
    public async Task Update_ReviewOrigin_IsReportedInTheEventAsync()
    {
        Context context = Create();
        await context.Service.InitializeAsync(Token);
        context.Changes.Clear();

        await context.Service.UpdateAsync(profile => profile with { Allowlist = [Entry("a")] }, ProfileChangeOrigin.Review, profileName: null, Token);

        ProfileChangedEventArgs change = Assert.Single(context.Changes);
        Assert.Equal((ProfileChangeReason.Edited, ProfileChangeOrigin.Review), (change.Reason, change.Origin));
    }

    [Fact]
    public async Task Update_OtherProfile_ChangesItOnDiskAndRaisesNothingAsync()
    {
        Context context = Create();
        await context.Service.InitializeAsync(Token);
        await context.Service.CreateAsync("Khác", Token);
        await context.Service.SelectAsync(DefaultName, Token);
        context.Changes.Clear();

        ProfileOperationResult result = await context.Service.UpdateAsync(
            profile => profile with { Allowlist = [Entry("x")] },
            ProfileChangeOrigin.Review,
            "Khác",
            Token);

        Assert.True(result.IsSuccess);
        Assert.Empty(context.Changes);
        Assert.Empty(context.Service.Current.Allowlist);
        Assert.Equal("x", Assert.Single((await context.Store.LoadAsync("Khác", Token)).Profile!.Allowlist).Value);
    }

    [Fact]
    public async Task Update_OtherProfileDoesNotExist_ReturnsNotFoundAsync()
    {
        Context context = Create();
        await context.Service.InitializeAsync(Token);

        ProfileOperationResult result = await context.Service.UpdateAsync(profile => profile, ProfileChangeOrigin.Review, "Không có", Token);

        Assert.Equal(ProfileErrorCode.NotFound, result.Error);
    }

    [Fact]
    public async Task Update_SaveFails_KeepsTheCurrentProfileAndRaisesNothingAsync()
    {
        Context context = Create(BlockedFolder());
        await context.Service.InitializeAsync(Token);
        Profile before = context.Service.Current;
        context.Changes.Clear();

        ProfileOperationResult result = await context.Service.UpdateAsync(profile => profile with { Allowlist = [Entry("a")] }, Token);

        Assert.Equal(ProfileErrorCode.WriteFailed, result.Error);
        Assert.Same(before, context.Service.Current);
        Assert.Empty(context.Changes);
    }

    [Fact]
    public async Task Update_NameTakenByARename_KeepsTheCurrentProfileAsync()
    {
        Context context = Create();
        await context.Service.InitializeAsync(Token);
        await context.Service.CreateAsync("Khác", Token);
        await context.Service.SelectAsync(DefaultName, Token);
        context.Changes.Clear();

        ProfileOperationResult result = await context.Service.UpdateAsync(profile => profile with { Name = "Khác" }, Token);

        Assert.Equal(ProfileErrorCode.NameTaken, result.Error);
        Assert.Equal(DefaultName, context.Service.Current.Name);
        Assert.Empty(context.Changes);
    }

    [Fact]
    public async Task Create_MakesAProfileLikeTheDefaultAndSelectsItAsync()
    {
        Context context = Create();
        await context.Service.InitializeAsync(Token);
        await context.Service.UpdateAsync(profile => profile with { Allowlist = [Entry("a")] }, Token);
        context.Changes.Clear();
        int namesChanged = context.NamesChangedCount;

        ProfileOperationResult result = await context.Service.CreateAsync("  Hợp đồng  ", Token);

        Assert.Equal("Hợp đồng", result.Name);
        Assert.Equal("Hợp đồng", context.Service.Current.Name);
        Assert.Equal(DefaultProfile.Create("x").Rules, context.Service.Current.Rules);
        Assert.Empty(context.Service.Current.Allowlist);
        Assert.Equal(["Hợp đồng", DefaultName], context.Service.Names);
        Assert.Equal(namesChanged + 1, context.NamesChangedCount);
        Assert.Equal(ProfileChangeReason.Selected, Assert.Single(context.Changes).Reason);
        Assert.Equal("Hợp đồng", (await context.Settings.LoadAsync(Token)).LastProfileName);
        Assert.True((await context.Store.LoadAsync("Hợp đồng", Token)).IsSuccess);
    }

    [Theory]
    [InlineData("", ProfileErrorCode.InvalidName)]
    [InlineData("   ", ProfileErrorCode.InvalidName)]
    [InlineData("mặc ĐỊNH", ProfileErrorCode.NameTaken)]
    public async Task Create_InvalidName_FailsAndKeepsTheCurrentAsync(string name, ProfileErrorCode expected)
    {
        Context context = Create();
        await context.Service.InitializeAsync(Token);
        context.Changes.Clear();

        ProfileOperationResult result = await context.Service.CreateAsync(name, Token);

        Assert.Equal(expected, result.Error);
        Assert.Equal(DefaultName, context.Service.Current.Name);
        Assert.Empty(context.Changes);
        Assert.Equal([DefaultName], context.Service.Names);
    }

    [Fact]
    public async Task Rename_ChangesTheNameOfTheCurrentProfileAndRaisesEditedAsync()
    {
        Context context = Create();
        await context.Service.InitializeAsync(Token);
        context.Changes.Clear();

        ProfileOperationResult result = await context.Service.RenameAsync("Công việc", Token);

        Assert.Equal("Công việc", result.Name);
        Assert.Equal("Công việc", context.Service.Current.Name);
        Assert.Equal(["Công việc"], context.Service.Names);
        Assert.Equal(ProfileChangeReason.Edited, Assert.Single(context.Changes).Reason);
        Assert.Equal("Công việc", (await context.Settings.LoadAsync(Token)).LastProfileName);
        Assert.Equal(ProfileErrorCode.NotFound, (await context.Store.LoadAsync(DefaultName, Token)).Error);
    }

    [Fact]
    public async Task Rename_NameOfAnotherProfile_FailsAsync()
    {
        Context context = Create();
        await context.Service.InitializeAsync(Token);
        await context.Service.CreateAsync("Khác", Token);
        context.Changes.Clear();

        ProfileOperationResult result = await context.Service.RenameAsync(DefaultName, Token);

        Assert.Equal(ProfileErrorCode.NameTaken, result.Error);
        Assert.Equal("Khác", context.Service.Current.Name);
        Assert.Empty(context.Changes);
    }

    [Fact]
    public async Task Rename_BlankOrSameName_ChangesNothingAsync()
    {
        Context context = Create();
        await context.Service.InitializeAsync(Token);
        context.Changes.Clear();

        Assert.Equal(ProfileErrorCode.InvalidName, (await context.Service.RenameAsync("  ", Token)).Error);
        Assert.True((await context.Service.RenameAsync(" " + DefaultName + " ", Token)).IsSuccess);

        Assert.Empty(context.Changes);
        Assert.Equal(DefaultName, context.Service.Current.Name);
    }

    [Fact]
    public async Task Duplicate_CopiesTheContentUnderANumberedNameAndSelectsTheCopyAsync()
    {
        Context context = Create();
        await context.Service.InitializeAsync(Token);
        await context.Service.UpdateAsync(profile => profile with { Allowlist = [Entry("a")] }, Token);
        context.Changes.Clear();

        ProfileOperationResult first = await context.Service.DuplicateAsync(Token);
        await context.Service.SelectAsync(DefaultName, Token);
        ProfileOperationResult second = await context.Service.DuplicateAsync(Token);

        Assert.Equal("Mặc định (bản sao)", first.Name);
        Assert.Equal("Mặc định (bản sao 2)", second.Name);
        Assert.Equal("Mặc định (bản sao 2)", context.Service.Current.Name);
        Assert.Equal("a", Assert.Single(context.Service.Current.Allowlist).Value);
        Assert.Equal(3, context.Service.Names.Count);
        Assert.Equal("Mặc định (bản sao 2)", (await context.Settings.LoadAsync(Token)).LastProfileName);
    }

    [Fact]
    public async Task Delete_SelectsTheFirstRemainingProfileAsync()
    {
        Context context = Create();
        await context.Service.InitializeAsync(Token);
        await context.Service.CreateAsync("Khác", Token);
        context.Changes.Clear();

        ProfileOperationResult result = await context.Service.DeleteAsync(Token);

        Assert.Equal("Khác", result.Name);
        Assert.Equal(DefaultName, context.Service.Current.Name);
        Assert.Equal([DefaultName], context.Service.Names);
        Assert.Equal(ProfileChangeReason.Selected, Assert.Single(context.Changes).Reason);
        Assert.Equal(ProfileErrorCode.NotFound, (await context.Store.LoadAsync("Khác", Token)).Error);
        Assert.Equal(DefaultName, (await context.Settings.LoadAsync(Token)).LastProfileName);
    }

    [Fact]
    public async Task Delete_TheLastProfile_CreatesTheDefaultAgainAsync()
    {
        Context context = Create();
        await context.Service.InitializeAsync(Token);
        await context.Service.UpdateAsync(profile => profile with { Allowlist = [Entry("a")] }, Token);
        context.Changes.Clear();

        ProfileOperationResult result = await context.Service.DeleteAsync(Token);

        Assert.True(result.IsSuccess);
        Assert.Equal(DefaultName, context.Service.Current.Name);
        Assert.Empty(context.Service.Current.Allowlist);
        Assert.Equal([DefaultName], context.Service.Names);
        Assert.Single(context.Changes);
        Assert.True((await context.Store.LoadAsync(DefaultName, Token)).IsSuccess);
    }

    [Fact]
    public async Task Import_NameInUse_GetsANumberAndBecomesCurrentAsync()
    {
        Context context = Create();
        await context.Service.InitializeAsync(Token);
        await context.Service.UpdateAsync(profile => profile with { Allowlist = [Entry("a")] }, Token);
        string path = Path.Combine(_root, "export.json");
        Assert.True((await context.Service.ExportAsync(path, Token)).IsSuccess);
        context.Changes.Clear();

        ProfileOperationResult result = await context.Service.ImportAsync(path, Token);

        Assert.Equal("Mặc định (2)", result.Name);
        Assert.Equal("Mặc định (2)", context.Service.Current.Name);
        Assert.Equal("a", Assert.Single(context.Service.Current.Allowlist).Value);
        Assert.Equal([DefaultName, "Mặc định (2)"], context.Service.Names);
        Assert.Equal(ProfileChangeReason.Selected, Assert.Single(context.Changes).Reason);
        Assert.Equal("Mặc định (2)", (await context.Settings.LoadAsync(Token)).LastProfileName);
    }

    [Fact]
    public async Task Import_FileIsNotAProfile_FailsAndKeepsTheCurrentAsync()
    {
        Context context = Create();
        await context.Service.InitializeAsync(Token);
        string path = Path.Combine(_root, "bad.json");
        await File.WriteAllTextAsync(path, "not json", Token);
        context.Changes.Clear();

        Assert.Equal(ProfileErrorCode.Corrupted, (await context.Service.ImportAsync(path, Token)).Error);
        Assert.Equal(ProfileErrorCode.NotFound, (await context.Service.ImportAsync(Path.Combine(_root, "none.json"), Token)).Error);

        Assert.Equal(DefaultName, context.Service.Current.Name);
        Assert.Empty(context.Changes);
    }

    [Fact]
    public async Task Export_WritesTheCurrentProfileAsync()
    {
        Context context = Create();
        await context.Service.InitializeAsync(Token);
        await context.Service.UpdateAsync(profile => profile with { Allowlist = [Entry("a")] }, Token);
        string path = Path.Combine(_root, "out.json");

        ProfileOperationResult result = await context.Service.ExportAsync(path, Token);

        Assert.True(result.IsSuccess);
        Assert.Contains("\"a\"", await File.ReadAllTextAsync(path, Token), StringComparison.Ordinal);
    }

    [Fact]
    public async Task RestoreDefault_WhenTheDefaultIsInUse_RaisesEditedWithTheBuiltInRulesAsync()
    {
        Context context = Create();
        await context.Service.InitializeAsync(Token);
        await context.Service.UpdateAsync(profile => profile with { Allowlist = [Entry("a")], Rules = [] }, Token);
        context.Changes.Clear();

        ProfileOperationResult result = await context.Service.RestoreDefaultAsync(Token);

        Assert.True(result.IsSuccess);
        Assert.Equal(FindingKinds.BuiltInOrder.Count, context.Service.Current.Rules.Count);
        Assert.Empty(context.Service.Current.Allowlist);
        Assert.Equal(ProfileChangeReason.Edited, Assert.Single(context.Changes).Reason);
    }

    [Fact]
    public async Task Operations_WithoutInitialize_WaitForTheFirstReadingAsync()
    {
        Context context = Create();

        ProfileOperationResult result = await context.Service.CreateAsync("Khác", Token);

        Assert.True(result.IsSuccess);
        Assert.Equal(["Khác", DefaultName], context.Service.Names);
    }

    [Fact]
    public async Task Events_RaisedOffTheUiThread_ArePostedToTheUiContextAsync()
    {
        var uiContext = new QueueContext();
        Context context = Create(uiContext: uiContext);
        await Task.Run(() => context.Service.InitializeAsync(Token), Token);
        Assert.Empty(context.Changes);
        uiContext.RunAll();
        context.Changes.Clear();

        await Task.Run(() => context.Service.CreateAsync("Khác", Token), Token);

        // The state is already changed; only the announcement waits for the UI thread.
        Assert.Equal("Khác", context.Service.Current.Name);
        Assert.Empty(context.Changes);
        uiContext.RunAll();
        Assert.Equal("Khác", Assert.Single(context.Changes).Profile.Name);
    }

    [Fact]
    public void Constructor_NullStore_Throws()
    {
        using var settings = new SettingsStore(Path.Combine(_root, "s.json"));
        using var settingsService = new SettingsService(settings);

        Assert.Throws<ArgumentNullException>(() => new ActiveProfileService(null!, settingsService));
    }

    // A path below a file: nothing can be created there, so reading falls back and saving fails like a full or locked disk.
    private string BlockedFolder()
    {
        string blocker = Path.Combine(_root, "blocker-" + Guid.NewGuid().ToString("N"));
        File.WriteAllText(blocker, "x");
        return Path.Combine(blocker, "profiles");
    }

    private sealed class QueueContext : SynchronizationContext
    {
        private readonly Queue<(SendOrPostCallback Callback, object? State)> _queue = new();

        public override void Post(SendOrPostCallback d, object? state)
        {
            lock (_queue)
            {
                _queue.Enqueue((d, state));
            }
        }

        public void RunAll()
        {
            while (true)
            {
                (SendOrPostCallback Callback, object? State) item;
                lock (_queue)
                {
                    if (!_queue.TryDequeue(out item))
                    {
                        return;
                    }
                }

                item.Callback(item.State);
            }
        }
    }
}
