using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Veil.App.Services;
using Veil.Core.Pipeline;
using Veil.Core.Restoration;

namespace Veil.App.ViewModels.Export;

/// <summary>Creates the export screen of a batch; the screen needs the export service, the stores, the pickers and the shell.</summary>
public sealed class ExportViewModelFactory
{
    private readonly ApplyService _applyService;
    private readonly ISettingsService _settings;
    private readonly IFilePickerService _filePicker;
    private readonly IShellService _shell;
    private readonly ReportWriter _reportWriter;
    private readonly IReportText _reportText;
    private readonly ISecretStore _secrets;
    private readonly RecoveryKeyStore _keyStore;
    private readonly IDialogService _dialogs;
    private readonly IClipboardService _clipboard;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<ExportViewModel> _logger;

    /// <summary>Initializes the factory.</summary>
    /// <param name="applyService">Writes the new files.</param>
    /// <param name="settings">Gives the options the screen starts with, and saves them and the recent files.</param>
    /// <param name="filePicker">Lets the user pick a folder and the place of the report.</param>
    /// <param name="shell">Opens the new files and their folders.</param>
    /// <param name="reportWriter">Writes the report.</param>
    /// <param name="reportText">Gives the texts of the report and of the error codes.</param>
    /// <param name="secrets">Keeps the password of the recovery keys on this machine.</param>
    /// <param name="keyStore">Saves the recovery key of an export that allows restore.</param>
    /// <param name="dialogs">Shows the dialog that sets the recovery password.</param>
    /// <param name="clipboard">Copies the instruction for the AI.</param>
    /// <param name="timeProvider">The clock of the delay of saving and of the time of the report.</param>
    /// <param name="logger">Receives counts and codes only.</param>
    public ExportViewModelFactory(
        ApplyService applyService,
        ISettingsService settings,
        IFilePickerService filePicker,
        IShellService shell,
        ReportWriter reportWriter,
        IReportText reportText,
        ISecretStore secrets,
        RecoveryKeyStore keyStore,
        IDialogService dialogs,
        IClipboardService clipboard,
        TimeProvider timeProvider,
        ILogger<ExportViewModel>? logger = null)
    {
        ArgumentNullException.ThrowIfNull(applyService);
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(filePicker);
        ArgumentNullException.ThrowIfNull(shell);
        ArgumentNullException.ThrowIfNull(reportWriter);
        ArgumentNullException.ThrowIfNull(reportText);
        ArgumentNullException.ThrowIfNull(secrets);
        ArgumentNullException.ThrowIfNull(keyStore);
        ArgumentNullException.ThrowIfNull(dialogs);
        ArgumentNullException.ThrowIfNull(clipboard);
        ArgumentNullException.ThrowIfNull(timeProvider);

        _applyService = applyService;
        _settings = settings;
        _filePicker = filePicker;
        _shell = shell;
        _reportWriter = reportWriter;
        _reportText = reportText;
        _secrets = secrets;
        _keyStore = keyStore;
        _dialogs = dialogs;
        _clipboard = clipboard;
        _timeProvider = timeProvider;
        _logger = logger ?? NullLogger<ExportViewModel>.Instance;
    }

    /// <summary>Creates the screen of a batch; it takes progress reports on the UI thread, so call this on the UI thread.</summary>
    /// <param name="request">The request of the review (its options are replaced by the ones the user chooses on the screen).</param>
    /// <param name="excludedFileCount">The number of files of the page that are not in the request.</param>
    /// <returns>The export screen, in the options step; it starts with the settings in use now.</returns>
    public ExportViewModel Create(ExportRequest request, int excludedFileCount) =>
        new(
            request,
            excludedFileCount,
            _applyService.ExportAsync,
            _settings,
            _filePicker,
            _shell,
            _reportWriter,
            _reportText,
            _secrets,
            _keyStore,
            _dialogs,
            _clipboard,
            _timeProvider,
            _logger,
            TimeSpan.FromMilliseconds(400),
            SynchronizationContext.Current);
}
