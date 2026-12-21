using Microsoft.Extensions.DependencyInjection;
using Veil.App.Services;
using Veil.App.Tests.ViewModels;
using Veil.App.Tests.ViewModels.CleanFiles;
using Veil.App.ViewModels.Export;
using Veil.App.ViewModels.Review;
using Veil.Core.Documents;
using Veil.Core.Documents.Docx;
using Veil.Core.Documents.PlainText;
using Veil.Core.Documents.Xls;
using Veil.Core.Documents.Xlsx;
using Veil.Core.Metadata;
using Veil.Core.Pipeline;
using Veil.Core.Profiles;
using Veil.Core.Restoration;
using Xunit;

namespace Veil.App.Tests.Services;

public sealed class ServiceRegistrationTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "veil-di-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_folder))
        {
            Directory.Delete(_folder, recursive: true);
        }
    }

    private ServiceProvider Build(bool withLogging)
    {
        var services = new ServiceCollection();
        if (withLogging)
        {
            services.AddLogging();
        }

        services.AddVeilCore(_folder, "Mặc định");
        return services.BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AddVeilCore_ResolvesThePipelineServices(bool withLogging)
    {
        using ServiceProvider provider = Build(withLogging);

        Assert.NotNull(provider.GetRequiredService<BatchRunner>());
        Assert.NotNull(provider.GetRequiredService<ApplyService>());
        Assert.NotNull(provider.GetRequiredService<ProfileStore>());
        Assert.NotNull(provider.GetRequiredService<SettingsStore>());
        Assert.NotNull(provider.GetRequiredService<ReportWriter>());
        Assert.NotNull(provider.GetRequiredService<MetadataCleaner>());
        Assert.NotNull(provider.GetRequiredService<ReviewViewModelFactory>());
        Assert.IsType<ActiveProfileService>(provider.GetRequiredService<IActiveProfileService>());
        Assert.IsType<SettingsService>(provider.GetRequiredService<ISettingsService>());
        Assert.IsType<ShellService>(provider.GetRequiredService<IShellService>());
        Assert.IsType<ReportText>(provider.GetRequiredService<IReportText>());
        Assert.Same(TimeProvider.System, provider.GetRequiredService<TimeProvider>());
    }

    [Fact]
    public void AddVeilCore_SettingsService_IsOneInstanceAndStartsWithTheSeed()
    {
        var services = new ServiceCollection();
        services.AddVeilCore(_folder, "Mặc định", AppSettings.Default with { Theme = ThemePreference.Dark });
        using ServiceProvider provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });

        ISettingsService settings = provider.GetRequiredService<ISettingsService>();

        Assert.Same(settings, provider.GetRequiredService<ISettingsService>());
        Assert.Equal(ThemePreference.Dark, settings.Current.Theme);
    }

    [Fact]
    public void AddVeilCore_RegistersTheFourHandlers()
    {
        using ServiceProvider provider = Build(withLogging: false);

        IDocumentHandler[] handlers = [.. provider.GetServices<IDocumentHandler>()];

        Assert.Equal(
            [typeof(DocxHandler), typeof(PlainTextHandler), typeof(XlsHandler), typeof(XlsxHandler)],
            handlers.Select(handler => handler.GetType()).OrderBy(type => type.Name, StringComparer.Ordinal));
        Assert.Equal(4, handlers.Select(handler => handler.Type).Distinct().Count());
    }

    [Fact]
    public void AddVeilCore_ServicesAreSingletons()
    {
        using ServiceProvider provider = Build(withLogging: true);

        Assert.Same(provider.GetRequiredService<BatchRunner>(), provider.GetRequiredService<BatchRunner>());
        Assert.Same(provider.GetRequiredService<ApplyService>(), provider.GetRequiredService<ApplyService>());
        Assert.Same(provider.GetRequiredService<ProfileStore>(), provider.GetRequiredService<ProfileStore>());
        Assert.Same(provider.GetRequiredService<SettingsStore>(), provider.GetRequiredService<SettingsStore>());
        Assert.Same(provider.GetRequiredService<ReviewViewModelFactory>(), provider.GetRequiredService<ReviewViewModelFactory>());
        Assert.Same(provider.GetRequiredService<IActiveProfileService>(), provider.GetRequiredService<IActiveProfileService>());
        Assert.Same(provider.GetRequiredService<IReportText>(), provider.GetRequiredService<IReportText>());
    }

    [Fact]
    public void AddVeilCore_ExportFactory_IsResolvedWhenTheHostRegistersThePicker()
    {
        var services = new ServiceCollection();
        services.AddVeilCore(_folder, "Mặc định");
        services.AddSingleton<IFilePickerService, FakeFilePickerService>();
        services.AddSingleton<IDialogService, FakeDialogService>();
        services.AddSingleton<IClipboardService, FakeClipboardService>();
        using ServiceProvider provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });

        Assert.NotNull(provider.GetRequiredService<ExportViewModelFactory>());
        Assert.Same(provider.GetRequiredService<ExportViewModelFactory>(), provider.GetRequiredService<ExportViewModelFactory>());
        Assert.Same(provider.GetRequiredService<IShellService>(), provider.GetRequiredService<IShellService>());
    }

    [Fact]
    public void AddVeilCore_RegistersTheRecoveryKeyStoreInTheDataFolderAndTheSecretStore()
    {
        using ServiceProvider provider = Build(withLogging: true);

        var keys = provider.GetRequiredService<RecoveryKeyStore>();
        ISecretStore secrets = provider.GetRequiredService<ISecretStore>();

        Assert.Equal(Path.Combine(_folder, "keys"), keys.Folder);
        Assert.Same(keys, provider.GetRequiredService<RecoveryKeyStore>());
        Assert.Same(secrets, provider.GetRequiredService<ISecretStore>());
        Assert.IsType(OperatingSystem.IsWindows() ? typeof(DpapiSecretStore) : typeof(UnavailableSecretStore), secrets);
        Assert.False(secrets.HasPassword);
    }

    [Fact]
    public async Task AddVeilCore_StoresUseTheDataFolderAndTheDefaultProfileNameAsync()
    {
        using ServiceProvider provider = Build(withLogging: false);
        var profiles = provider.GetRequiredService<ProfileStore>();

        await profiles.EnsureDefaultAsync(TestContext.Current.CancellationToken);
        await provider.GetRequiredService<SettingsStore>().SaveAsync(AppSettings.Default, TestContext.Current.CancellationToken);

        Assert.True(File.Exists(Path.Combine(_folder, "settings.json")));
        Assert.True(File.Exists(Path.Combine(_folder, "profiles", "Mặc định.json")));
    }

    [Fact]
    public void AddVeilCore_BlankFolder_Throws() =>
        Assert.Throws<ArgumentException>(() => new ServiceCollection().AddVeilCore(" ", "Mặc định"));
}
