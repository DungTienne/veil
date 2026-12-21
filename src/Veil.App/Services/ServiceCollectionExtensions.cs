using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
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

namespace Veil.App.Services;

/// <summary>Registers the services of <c>Veil.Core</c> and the report texts of the App.</summary>
internal static class ServiceCollectionExtensions
{
    internal const string SettingsFileName = "settings.json";
    private const string ProfilesFolderName = "profiles";

    /// <summary>Registers the document handlers, the pipeline, the stores, the active profile service, the report writer and the factories of the review and export screens as singletons.</summary>
    /// <param name="services">The collection to add to.</param>
    /// <param name="dataFolder">The folder of the user data (<c>%APPDATA%\Veil</c>, or the folder of <c>VEIL_DATA_DIR</c>): <c>settings.json</c> and the <c>profiles</c> folder go inside.</param>
    /// <param name="defaultProfileName">The name of the default profile (a UI string).</param>
    /// <param name="initialSettings">The settings the app read before the window opened; null makes the settings service read the file when it is initialized.</param>
    /// <returns>The same collection.</returns>
    public static IServiceCollection AddVeilCore(this IServiceCollection services, string dataFolder, string defaultProfileName, AppSettings? initialSettings = null)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentException.ThrowIfNullOrWhiteSpace(dataFolder);
        ArgumentException.ThrowIfNullOrWhiteSpace(defaultProfileName);

        services.TryAddSingleton(TimeProvider.System);

        // Stateless handlers, shared by the scan and the export.
        services.AddSingleton<IDocumentHandler>(_ => new DocxHandler());
        services.AddSingleton<IDocumentHandler>(_ => new XlsxHandler());
        services.AddSingleton<IDocumentHandler>(_ => new XlsHandler());
        services.AddSingleton<IDocumentHandler>(_ => new PlainTextHandler());
        services.AddSingleton(_ => new MetadataCleaner());

        // Factories because the constructors have optional parameters (logger, random, clock).
        services.AddSingleton(provider => new BatchRunner(
            provider.GetServices<IDocumentHandler>(),
            provider.GetService<ILogger<BatchRunner>>(),
            provider.GetRequiredService<TimeProvider>()));
        services.AddSingleton(provider => new ApplyService(
            provider.GetServices<IDocumentHandler>(),
            provider.GetRequiredService<MetadataCleaner>(),
            provider.GetService<ILogger<ApplyService>>(),
            random: null,
            provider.GetRequiredService<TimeProvider>()));

        services.AddSingleton(provider => new RestoreService(
            provider.GetServices<IDocumentHandler>(),
            provider.GetService<ILogger<RestoreService>>(),
            provider.GetRequiredService<TimeProvider>()));

        // The recovery keys live in the keys folder of the data folder; their password is kept with Windows DPAPI (nothing is saved elsewhere).
        services.AddSingleton(provider => new RecoveryKeyStore(dataFolder, provider.GetService<ILogger<RecoveryKeyStore>>()));
        services.AddSingleton<ISecretStore>(provider => OperatingSystem.IsWindows()
            ? new DpapiSecretStore(dataFolder, provider.GetService<ILogger<DpapiSecretStore>>())
            : new UnavailableSecretStore());

        services.AddSingleton(provider => new SettingsStore(
            Path.Combine(dataFolder, SettingsFileName),
            provider.GetService<ILogger<SettingsStore>>()));
        services.AddSingleton(provider => new ProfileStore(
            Path.Combine(dataFolder, ProfilesFolderName),
            defaultProfileName,
            provider.GetService<ILogger<ProfileStore>>()));

        // The settings in use by the whole app; the screens read them and change them only through this service.
        services.AddSingleton<ISettingsService>(provider => new SettingsService(
            provider.GetRequiredService<SettingsStore>(),
            initialSettings,
            provider.GetService<ILogger<SettingsService>>()));

        // The profile in use by the whole app; the screens read it and change it only through this service.
        services.AddSingleton<IActiveProfileService>(provider => new ActiveProfileService(
            provider.GetRequiredService<ProfileStore>(),
            provider.GetRequiredService<ISettingsService>(),
            provider.GetService<ILogger<ActiveProfileService>>()));

        // Makes the review of a batch; it needs the active profile (to save the allowlist), the settings (values hidden) and the clock (for its delays).
        services.AddSingleton(provider => new ReviewViewModelFactory(
            provider.GetRequiredService<IActiveProfileService>(),
            provider.GetRequiredService<ISettingsService>(),
            provider.GetRequiredService<TimeProvider>(),
            provider.GetService<ILogger<ReviewViewModel>>()));

        services.AddSingleton(_ => new ReportWriter());
        services.AddSingleton<IReportText, ReportText>();

        // Opens files and folders. The pickers, the dialogs and the clipboard are registered by the host because they need the main window.
        services.AddSingleton<IShellService>(provider => new ShellService(provider.GetService<ILogger<ShellService>>()));

        // Makes the export screen of a batch. A factory, so the host decides which picker the screen gets.
        services.AddSingleton(provider => new ExportViewModelFactory(
            provider.GetRequiredService<ApplyService>(),
            provider.GetRequiredService<ISettingsService>(),
            provider.GetRequiredService<IFilePickerService>(),
            provider.GetRequiredService<IShellService>(),
            provider.GetRequiredService<ReportWriter>(),
            provider.GetRequiredService<IReportText>(),
            provider.GetRequiredService<ISecretStore>(),
            provider.GetRequiredService<RecoveryKeyStore>(),
            provider.GetRequiredService<IDialogService>(),
            provider.GetRequiredService<IClipboardService>(),
            provider.GetRequiredService<TimeProvider>(),
            provider.GetService<ILogger<ExportViewModel>>()));
        return services;
    }
}
