using Microsoft.Extensions.DependencyInjection;
using Veil.App.Resources;
using Veil.App.Services;
using Veil.App.Tests.ViewModels.CleanFiles;
using Veil.App.ViewModels;
using Veil.App.ViewModels.Restore;
using Xunit;

namespace Veil.App.Tests.ViewModels.Restore;

/// <summary>The restore page is wired into the container and into the navigation rail.</summary>
public sealed class RestoreViewModelRegistrationTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "veil-restore-di-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_folder))
        {
            Directory.Delete(_folder, recursive: true);
        }
    }

    private ServiceProvider Build()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddVeilCore(_folder, "Mặc định");
        services.AddSingleton<IFilePickerService>(new FakeFilePickerService());
        services.AddSingleton<IDialogService>(new FakeDialogService());
        services.AddSingleton<IClipboardService>(new FakeClipboardService());
        services.AddSingleton<INavigationService, NavigationService>();
        services.AddSingleton<DialogHostViewModel>();
        services.AddTransient<CleanFilesViewModel>();
        services.AddTransient<RestoreViewModel>();
        services.AddSingleton<MainWindowViewModel>();
        return services.BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });
    }

    [Fact]
    public void Container_BuildsThePage_WithThePublicConstructor()
    {
        using ServiceProvider provider = Build();

        using RestoreViewModel page = provider.GetRequiredService<RestoreViewModel>();

        Assert.Equal(RestoreStage.Input, page.Stage);
        Assert.Equal(RestoreMode.Files, page.Mode);
        Assert.Empty(page.Keys);
    }

    [Fact]
    public void Shell_HasTheRestoreItemBetweenPasteTextAndRules()
    {
        using ServiceProvider provider = Build();

        MainWindowViewModel shell = provider.GetRequiredService<MainWindowViewModel>();

        NavKey[] keys = [.. shell.NavItems.Select(static item => item.Key)];
        Assert.Equal([NavKey.CleanFiles, NavKey.PasteText, NavKey.Restore, NavKey.Rules, NavKey.Compare, NavKey.Settings], keys);
        NavItem restore = shell.NavItems.Single(static item => item.Key == NavKey.Restore);
        Assert.Equal(Strings.Shell_Restore_NavItem, restore.Label);
        Assert.Equal("arrow_counterclockwise", restore.IconName);
        Assert.True(restore.IsVisible);
        Assert.False(restore.IsFooter);
    }

    [Fact]
    public void Shell_SelectingTheRestoreItem_ShowsTheRestorePage()
    {
        using ServiceProvider provider = Build();
        MainWindowViewModel shell = provider.GetRequiredService<MainWindowViewModel>();

        shell.SelectedItem = shell.NavItems.Single(static item => item.Key == NavKey.Restore);

        Assert.IsType<RestoreViewModel>(shell.CurrentPage);
    }

    [Fact]
    public void Shell_NavigationRequestForRestore_SelectsTheRestoreItem()
    {
        using ServiceProvider provider = Build();
        MainWindowViewModel shell = provider.GetRequiredService<MainWindowViewModel>();

        provider.GetRequiredService<INavigationService>().NavigateTo(NavKey.Restore);

        Assert.Equal(NavKey.Restore, shell.SelectedItem!.Key);
        Assert.IsType<RestoreViewModel>(shell.CurrentPage);
    }
}
