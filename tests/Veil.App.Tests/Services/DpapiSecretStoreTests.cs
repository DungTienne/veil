using System.Runtime.Versioning;
using System.Text;
using Microsoft.Extensions.Logging;
using Veil.App.Services;
using Xunit;

namespace Veil.App.Tests.Services;

/// <summary>The DPAPI store over a real file in a temp folder. DPAPI exists on Windows only, so the tests skip elsewhere.</summary>
[SupportedOSPlatform("windows")]
public sealed class DpapiSecretStoreTests : IDisposable
{
    private const string Password = "matkhau-bi-mat-123";

    private readonly string _folder = Path.Combine(Path.GetTempPath(), "veil-secret-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_folder))
        {
            Directory.Delete(_folder, recursive: true);
        }
    }

    private string FilePath => Path.Combine(_folder, DpapiSecretStore.FileName);

    private static void RequireWindows() => Assert.SkipUnless(OperatingSystem.IsWindows(), "DPAPI exists on Windows only.");

    private DpapiSecretStore Create(ILogger<DpapiSecretStore>? logger = null) => new(_folder, logger);

    [Fact]
    public async Task NewStore_HasNoPasswordAsync()
    {
        RequireWindows();
        using DpapiSecretStore store = Create();

        Assert.False(store.HasPassword);
        Assert.Null(await store.TryGetPasswordAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Save_ThenGet_RoundTripsAsync()
    {
        RequireWindows();
        using DpapiSecretStore store = Create();

        Assert.True(await store.SavePasswordAsync(Password, TestContext.Current.CancellationToken));

        Assert.True(store.HasPassword);
        Assert.Equal(Password, await store.TryGetPasswordAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Save_KeepsNonAsciiPasswordsAsync()
    {
        RequireWindows();
        using DpapiSecretStore store = Create();
        const string vietnamese = "Mật-khẩu-Việt-đặc-biệt 123";

        await store.SavePasswordAsync(vietnamese, TestContext.Current.CancellationToken);

        Assert.Equal(vietnamese, await store.TryGetPasswordAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Save_WritesTheProtectedFileOnly_NotThePasswordAsync()
    {
        RequireWindows();
        using DpapiSecretStore store = Create();

        await store.SavePasswordAsync(Password, TestContext.Current.CancellationToken);

        byte[] bytes = await File.ReadAllBytesAsync(FilePath, TestContext.Current.CancellationToken);
        Assert.NotEmpty(bytes);
        Assert.False(bytes.AsSpan().IndexOf(Encoding.UTF8.GetBytes(Password)) >= 0, "The password must not appear in the file.");
        Assert.False(bytes.AsSpan().IndexOf(Encoding.Unicode.GetBytes(Password)) >= 0, "The password must not appear in the file.");
        Assert.Equal([DpapiSecretStore.FileName], Directory.EnumerateFiles(_folder).Select(Path.GetFileName));
    }

    [Fact]
    public async Task Save_ANewInstance_ReadsThePasswordOfTheSameAccountAsync()
    {
        RequireWindows();
        using (DpapiSecretStore first = Create())
        {
            await first.SavePasswordAsync(Password, TestContext.Current.CancellationToken);
        }

        using DpapiSecretStore second = Create();

        Assert.True(second.HasPassword);
        Assert.Equal(Password, await second.TryGetPasswordAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Save_AgainReplacesThePasswordAsync()
    {
        RequireWindows();
        using DpapiSecretStore store = Create();
        await store.SavePasswordAsync(Password, TestContext.Current.CancellationToken);

        await store.SavePasswordAsync("mat-khau-moi-456", TestContext.Current.CancellationToken);

        Assert.Equal("mat-khau-moi-456", await store.TryGetPasswordAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Save_EmptyPassword_IsRefusedAndKeepsTheOldOneAsync()
    {
        RequireWindows();
        using DpapiSecretStore store = Create();
        await store.SavePasswordAsync(Password, TestContext.Current.CancellationToken);

        Assert.False(await store.SavePasswordAsync(string.Empty, TestContext.Current.CancellationToken));

        Assert.Equal(Password, await store.TryGetPasswordAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Save_RaisesChangedAsync()
    {
        RequireWindows();
        using DpapiSecretStore store = Create();
        var raised = 0;
        store.Changed += (_, _) => raised++;

        await store.SavePasswordAsync(Password, TestContext.Current.CancellationToken);

        Assert.Equal(1, raised);
    }

    [Fact]
    public async Task Save_WhenTheFileCannotBeWritten_ReturnsFalseAndKeepsTheStateAsync()
    {
        RequireWindows();

        // A file where the data folder should be: nothing can be created below it.
        await File.WriteAllTextAsync(_folder, "x", TestContext.Current.CancellationToken);
        try
        {
            using DpapiSecretStore store = Create();
            var raised = 0;
            store.Changed += (_, _) => raised++;

            Assert.False(await store.SavePasswordAsync(Password, TestContext.Current.CancellationToken));

            Assert.False(store.HasPassword);
            Assert.Equal(0, raised);
        }
        finally
        {
            File.Delete(_folder);
        }
    }

    [Fact]
    public async Task Forget_RemovesThePasswordAndRaisesChangedAsync()
    {
        RequireWindows();
        using DpapiSecretStore store = Create();
        await store.SavePasswordAsync(Password, TestContext.Current.CancellationToken);
        var raised = 0;
        store.Changed += (_, _) => raised++;

        Assert.True(await store.ForgetAsync(TestContext.Current.CancellationToken));

        Assert.False(store.HasPassword);
        Assert.Null(await store.TryGetPasswordAsync(TestContext.Current.CancellationToken));
        Assert.False(File.Exists(FilePath));
        Assert.Equal(1, raised);
    }

    [Fact]
    public async Task Forget_WithoutAPassword_SucceedsAsync()
    {
        RequireWindows();
        using DpapiSecretStore store = Create();

        Assert.True(await store.ForgetAsync(TestContext.Current.CancellationToken));
        Assert.False(store.HasPassword);
    }

    [Fact]
    public async Task DamagedFile_CountsAsNoPasswordAsync()
    {
        RequireWindows();
        Directory.CreateDirectory(_folder);
        await File.WriteAllBytesAsync(FilePath, [1, 2, 3, 4, 5, 6, 7, 8], TestContext.Current.CancellationToken);
        using DpapiSecretStore store = Create();

        Assert.False(store.HasPassword);
        Assert.Null(await store.TryGetPasswordAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task DamagedFile_CanBeReplacedBySavingAsync()
    {
        RequireWindows();
        Directory.CreateDirectory(_folder);
        await File.WriteAllBytesAsync(FilePath, [9, 9, 9, 9], TestContext.Current.CancellationToken);
        using DpapiSecretStore store = Create();
        Assert.False(store.HasPassword);

        Assert.True(await store.SavePasswordAsync(Password, TestContext.Current.CancellationToken));

        Assert.Equal(Password, await store.TryGetPasswordAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task EmptyFile_CountsAsNoPasswordAsync()
    {
        RequireWindows();
        Directory.CreateDirectory(_folder);
        await File.WriteAllBytesAsync(FilePath, [], TestContext.Current.CancellationToken);
        using DpapiSecretStore store = Create();

        Assert.False(store.HasPassword);
    }

    [Fact]
    public async Task TheLog_NeverContainsThePasswordAsync()
    {
        RequireWindows();
        var logger = new ListLogger();
        using DpapiSecretStore store = Create(logger);

        await store.SavePasswordAsync(Password, TestContext.Current.CancellationToken);
        await File.WriteAllBytesAsync(FilePath, [1, 2, 3], TestContext.Current.CancellationToken);
        using DpapiSecretStore damaged = Create(logger);
        _ = damaged.HasPassword;
        await store.TryGetPasswordAsync(TestContext.Current.CancellationToken);
        await store.ForgetAsync(TestContext.Current.CancellationToken);

        Assert.NotEmpty(logger.Messages);
        Assert.All(logger.Messages, message => Assert.DoesNotContain(Password, message, StringComparison.Ordinal));
    }

    [Fact]
    public async Task UnavailableStore_NeverSavesAnythingAsync()
    {
        var store = new UnavailableSecretStore();

        Assert.False(store.HasPassword);
        Assert.False(await store.SavePasswordAsync(Password, TestContext.Current.CancellationToken));
        Assert.Null(await store.TryGetPasswordAsync(TestContext.Current.CancellationToken));
        Assert.True(await store.ForgetAsync(TestContext.Current.CancellationToken));
    }

    private sealed class ListLogger : ILogger<DpapiSecretStore>
    {
        public List<string> Messages { get; } = [];

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            Messages.Add(formatter(state, exception) + (exception?.ToString() ?? string.Empty));
    }
}
