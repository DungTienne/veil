using Microsoft.Extensions.DependencyInjection;
using Veil.App.Services;
using Veil.App.Tests.ViewModels.CleanFiles;
using Veil.App.Tests.ViewModels.Export;
using Veil.App.ViewModels.Settings;
using Xunit;

namespace Veil.App.Tests.ViewModels.Settings;

public sealed class SettingsViewModelRegistrationTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "veil-settings-di-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_folder))
        {
            Directory.Delete(_folder, recursive: true);
        }
    }

    [Fact]
    public void Container_BuildsThePage_WithThePublicConstructor()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddVeilCore(_folder, "Mặc định");
        services.AddSingleton<IFilePickerService>(new FakeFilePickerService());
        services.AddSingleton<IDialogService>(new FakeDialogService());
        services.AddSingleton<INavigationService, NavigationService>();
        services.AddSingleton<ILicenseTextLoader>(new FakeLicenseTextLoader());
        services.AddSingleton(new AppPaths(_folder, Path.Combine(_folder, "logs")));
        services.AddTransient<SettingsViewModel>();
        using ServiceProvider provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });

        using SettingsViewModel first = provider.GetRequiredService<SettingsViewModel>();

        Assert.Equal(Environment.ProcessorCount, first.CpuCount);
        // The real assembly version, so the test does not break on every release.
        Version version = typeof(SettingsViewModel).Assembly.GetName().Version!;
        Assert.StartsWith($"Phiên bản {version.ToString(3)}", first.VersionText, StringComparison.Ordinal);
    }
}
