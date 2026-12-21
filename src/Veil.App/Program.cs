using System.Globalization;
using Avalonia;
using Avalonia.Media;
using Avalonia.Threading;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Serilog;
using Veil.App.Resources;
using Veil.App.Services;
using Veil.App.ViewModels;
using Veil.App.ViewModels.Restore;
using Veil.App.ViewModels.Rules;
using Veil.App.ViewModels.Settings;
using Veil.App.Views;
using Veil.Core.Profiles;

namespace Veil.App;

internal static class Program
{
    private const string LogFileName = "veil-.log";
    private const string LogOutputTemplate =
        "{Timestamp:yyyy-MM-dd HH:mm:ss.fff zzz} [{Level:u3}] {Message:lj}{ExceptionDetail}{NewLine}";

    // Be Vietnam Pro is embedded as AvaloniaResource (assembly name is "Veil").
    private const string DefaultFontFamilyName = "avares://Veil/Assets/Fonts#Be Vietnam Pro";

    [STAThread]
    public static int Main(string[] args)
    {
        AppPaths paths = AppPaths.FromEnvironment();
        Log.Logger = CreateLogger(paths);
        RegisterUnhandledExceptionLogging();
        Log.Information("Veil {Version} starting", typeof(Program).Assembly.GetName().Version);
        if (paths.IsOverridden || paths.IsOverrideIgnored)
        {
            // Only whether the variable was used, not the path.
            Log.Information("{Variable}: used {Used}, ignored {Ignored}", AppPaths.DataFolderVariable, paths.IsOverridden, paths.IsOverrideIgnored);
        }

        IHost? host = null;
        try
        {
            host = CreateHost(args, paths);
            host.Start();
            return BuildAvaloniaApp(host.Services).StartWithClassicDesktopLifetime(args);
        }
        catch (Exception exception)
        {
            Log.Fatal(exception, "Veil terminated unexpectedly");
            throw;
        }
        finally
        {
            if (host is not null)
            {
                // Process exit is the one place where sync-over-async is acceptable.
                host.StopAsync(TimeSpan.FromSeconds(5)).GetAwaiter().GetResult();
                host.Dispose();
            }

            Log.Information("Veil shut down");
            Log.CloseAndFlush();
        }
    }

    // Must stay public static: the XAML previewer calls it. Without services the app shows no window.
    public static AppBuilder BuildAvaloniaApp() => BuildAvaloniaApp(null);

    private static AppBuilder BuildAvaloniaApp(IServiceProvider? services) =>
        AppBuilder.Configure(() => new App { Services = services })
            .UsePlatformDetect()
            .With(new FontManagerOptions { DefaultFamilyName = DefaultFontFamilyName })
            .LogToTrace();

    private static IHost CreateHost(string[] args, AppPaths paths)
    {
        var builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings
        {
            Args = args,
            ContentRootPath = AppContext.BaseDirectory,
        });

        builder.Logging.ClearProviders();
        builder.Services.AddSerilog(Log.Logger);

        // User data lives in %APPDATA%\Veil (settings.json and the profiles folder), or in VEIL_DATA_DIR when it is set.
        // The settings are read now (a small file) so the theme is known before the first window is created.
        builder.Services.AddVeilCore(paths.DataFolder, Strings.Profile_Default_Name, LoadInitialSettings(paths));

        builder.Services.AddSingleton<IThemeService, ThemeService>();
        builder.Services.AddSingleton<IClipboardService, ClipboardService>();
        builder.Services.AddSingleton<INavigationService, NavigationService>();
        builder.Services.AddSingleton<IFilePickerService, FilePickerService>();
        builder.Services.AddSingleton<ILicenseTextLoader, AvaloniaLicenseTextLoader>();
        builder.Services.AddSingleton(paths);
        builder.Services.AddSingleton<DialogHostViewModel>();
        builder.Services.AddSingleton<IDialogService, DialogService>();

        // Page view models are transient: MainWindowViewModel creates each once and caches it.
        builder.Services.AddTransient<CleanFilesViewModel>();
        builder.Services.AddTransient<PasteTextViewModel>();
        builder.Services.AddTransient<RestoreViewModel>();
        builder.Services.AddTransient<RulesViewModel>();
        builder.Services.AddTransient<SettingsViewModel>();

        builder.Services.AddSingleton<MainWindowViewModel>();
        builder.Services.AddSingleton<MainWindow>();

        return builder.Build();
    }

    // Process start is the one place where sync-over-async is acceptable: nothing else can run before the settings are known.
    private static AppSettings LoadInitialSettings(AppPaths paths)
    {
        try
        {
            using var loggerFactory = new Serilog.Extensions.Logging.SerilogLoggerFactory(Log.Logger);
            using var store = new SettingsStore(
                Path.Combine(paths.DataFolder, ServiceCollectionExtensions.SettingsFileName),
                loggerFactory.CreateLogger<SettingsStore>());
            return store.LoadAsync().GetAwaiter().GetResult();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            Log.Warning(exception, "Reading the settings failed; using the defaults");
            return AppSettings.Default;
        }
    }

    private static Serilog.Core.Logger CreateLogger(AppPaths paths)
    {
        var logDirectory = paths.LogFolder;

        return new LoggerConfiguration()
            .MinimumLevel.Information()
            .Enrich.With<SafeExceptionEnricher>()
            .WriteTo.File(
                Path.Combine(logDirectory, LogFileName),
                outputTemplate: LogOutputTemplate,
                formatProvider: CultureInfo.InvariantCulture,
                rollingInterval: RollingInterval.Day,
                retainedFileCountLimit: 7)
            .CreateLogger();
    }

    private static void RegisterUnhandledExceptionLogging()
    {
        // The enricher writes only exception types and stack traces, never exception messages.
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
        {
            if (e.ExceptionObject is Exception exception)
            {
                Log.Fatal(exception, "Unhandled exception (terminating: {IsTerminating})", e.IsTerminating);
                Log.CloseAndFlush();
            }
        };

        TaskScheduler.UnobservedTaskException += (_, e) =>
            Log.Error(e.Exception, "Unobserved task exception");
    }

    /// <summary>Logs unhandled exceptions from the UI thread; called once Avalonia has created its dispatcher.</summary>
    internal static void RegisterUiThreadExceptionLogging() =>
        Dispatcher.UIThread.UnhandledException += (_, e) =>
            Log.Error(e.Exception, "Unhandled UI thread exception");
}
