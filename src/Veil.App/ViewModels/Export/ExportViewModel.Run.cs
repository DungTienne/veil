using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using Veil.App.Resources;
using Veil.Core.Pipeline;

namespace Veil.App.ViewModels.Export;

// Writing the files: the start, the steps of the files, the cancel, and the end that makes the result.
public sealed partial class ExportViewModel
{
    /// <summary>Gets the progress of the whole export from 0 to 100 (files that are finished, of all files).</summary>
    [ObservableProperty]
    public partial double ProgressValue { get; private set; }

    /// <summary>Gets the progress text: <c>Đã xuất 3/5 file</c>; while cancelling, the text of the cancel.</summary>
    [ObservableProperty]
    public partial string ProgressText { get; private set; } = string.Empty;

    /// <summary>Gets a value indicating whether the user has asked to cancel and the export is ending.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(CancelCommand))]
    public partial bool IsCancelling { get; private set; }

    [RelayCommand(CanExecute = nameof(CanStart))]
    private Task StartAsync()
    {
        // ExecuteAsync does not look at CanExecute; the export must never start without the password that its key needs.
        if (!CanStart())
        {
            return Task.CompletedTask;
        }

        FlushSuffixSave();
        _runTask = RunAsync();
        return _runTask;
    }

    // With restore on, the key needs a password, so the export waits until one is set.
    private bool CanStart() => IsOptions && Rows.Count > 0 && !NeedsRecoveryPassword;

    // Asks the export to stop. Files that were finished stay; the file being written is removed by the export.
    [RelayCommand(CanExecute = nameof(CanCancel))]
    private void Cancel()
    {
        IsCancelling = true;
        ProgressText = Strings.Export_Progress_Cancelling_Text;
        CancelRun();
    }

    private bool CanCancel() => IsRunning && !IsCancelling;

    private void CancelRun()
    {
        try
        {
            _runCancellation?.Cancel();
        }
        catch (ObjectDisposedException)
        {
            // The export ended just now.
        }
    }

    private async Task RunAsync()
    {
        ErrorText = null;
        IsCancelling = false;
        foreach (ExportFileRowViewModel row in Rows)
        {
            row.ResetProgress();
        }

        ExportRequest request = _request with { Options = BuildOptions() };
        Stage = ExportStage.Running;
        UpdateProgress();
        LogExportStarted(Rows.Count, request.Options.MaxParallelFiles);

        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token);
        _runCancellation = cancellation;
        var progress = new RunProgress(this);
        ExportResult? result = null;
        try
        {
            // The export prepares all files before its first await, so the call goes to the pool to keep the UI free.
            result = await Task.Run(() => _runner(request, progress, cancellation.Token), CancellationToken.None);
        }
        catch (OperationCanceledException)
        {
            // Only the screen being disposed ends the export this way (a cancel by the user still returns a result).
        }
        catch (Exception exception)
        {
            LogExportFailed(exception);
        }
        finally
        {
            _runCancellation = null;
        }

        if (_lifetime.IsCancellationRequested)
        {
            return;
        }

        if (result is null || result.Files.Count != Rows.Count)
        {
            // Nothing was reported: show the options again so the user can try once more.
            foreach (ExportFileRowViewModel row in Rows)
            {
                row.ResetProgress();
            }

            ErrorText = Strings.Export_Start_Failed_Text;
            IsCancelling = false;
            Stage = ExportStage.Options;
            RefreshPredictions();
            return;
        }

        await CompleteAsync(request, result);
    }

    // Called for every report of the export, on the UI thread (or on the reporting thread without a UI context).
    private void ApplyProgress(ExportProgress progress)
    {
        if ((uint)progress.FileIndex >= (uint)Rows.Count)
        {
            return;
        }

        ExportFileRowViewModel row = Rows[progress.FileIndex];
        if (progress.Result is { } result)
        {
            row.SetResult(result);
        }
        else
        {
            row.SetPhase(progress.Phase);
        }

        UpdateProgress();
    }

    private void UpdateProgress()
    {
        int total = Rows.Count;
        int finished = Rows.Count(row => row.Outcome != ExportRowOutcome.Pending);
        ProgressValue = total == 0 ? 0 : 100.0 * finished / total;
        if (!IsCancelling)
        {
            ProgressText = string.Format(CultureInfo.CurrentCulture, _progressFormat, finished, total);
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Export started: {Count} files, {Parallel} at a time")]
    private partial void LogExportStarted(int count, int parallel);

    [LoggerMessage(Level = LogLevel.Error, Message = "The export failed")]
    private partial void LogExportFailed(Exception exception);

    /// <summary>Carries the reports of the export to the view model on the UI thread.</summary>
    private sealed class RunProgress(ExportViewModel owner) : IProgress<ExportProgress>
    {
        public void Report(ExportProgress value)
        {
            if (owner._uiContext is { } context)
            {
                // Post keeps the order of the reports and never blocks a worker.
                context.Post(_ => owner.ApplyProgress(value), null);
                return;
            }

            lock (owner._progressLock)
            {
                owner.ApplyProgress(value);
            }
        }
    }
}
