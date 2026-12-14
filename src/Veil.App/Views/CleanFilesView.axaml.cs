using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Veil.App.ViewModels;

namespace Veil.App.Views;

/// <summary>
/// The clean files page. All logic is in the view model; this class only does what needs the UI framework: starts the page
/// when it is shown, receives files dropped on the page, and ticks the time estimate once a second while a scan runs.
/// </summary>
public sealed partial class CleanFilesView : UserControl
{
    private readonly DispatcherTimer _estimateTimer = new() { Interval = TimeSpan.FromSeconds(1) };
    private CleanFilesViewModel? _observed;

    /// <summary>Initializes the page.</summary>
    public CleanFilesView()
    {
        InitializeComponent();

        _estimateTimer.Tick += OnEstimateTick;

        // The whole page takes drops (DragDrop.AllowDrop in the XAML); children only bubble the events up.
        AddHandler(DragDrop.DragEnterEvent, OnDragEnterOrOver);
        AddHandler(DragDrop.DragOverEvent, OnDragEnterOrOver);
        AddHandler(DragDrop.DragLeaveEvent, OnDragLeave);
        AddHandler(DragDrop.DropEvent, OnDropAsync);
    }

    /// <inheritdoc />
    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);

        if (DataContext is CleanFilesViewModel viewModel)
        {
            _observed = viewModel;
            viewModel.PropertyChanged += OnViewModelPropertyChanged;
            UpdateTimer();
            _ = InitializeAsync(viewModel);
        }
    }

    /// <inheritdoc />
    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);

        _estimateTimer.Stop();
        if (_observed is not null)
        {
            _observed.PropertyChanged -= OnViewModelPropertyChanged;
            _observed = null;
        }

        SetDragOver(false);
    }

    private static async Task InitializeAsync(CleanFilesViewModel viewModel)
    {
        try
        {
            await viewModel.InitializeAsync();
        }
        catch (OperationCanceledException)
        {
            // The page was disposed while it was starting.
        }
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(CleanFilesViewModel.IsScanning))
        {
            UpdateTimer();
        }
    }

    // The timer runs only while a scan runs and the page is shown.
    private void UpdateTimer()
    {
        if (_observed is { IsScanning: true })
        {
            _estimateTimer.Start();
        }
        else
        {
            _estimateTimer.Stop();
        }
    }

    private void OnEstimateTick(object? sender, EventArgs e) => _observed?.RefreshEstimate();

    private void OnDragEnterOrOver(object? sender, DragEventArgs e)
    {
        bool hasFiles = e.DataTransfer.Contains(DataFormat.File);
        e.DragEffects = hasFiles ? DragDropEffects.Copy : DragDropEffects.None;
        SetDragOver(hasFiles);
        e.Handled = true;
    }

    private void OnDragLeave(object? sender, DragEventArgs e)
    {
        SetDragOver(false);
        e.Handled = true;
    }

    private async void OnDropAsync(object? sender, DragEventArgs e)
    {
        SetDragOver(false);
        e.Handled = true;

        if (DataContext is not CleanFilesViewModel viewModel)
        {
            return;
        }

        // Only local files and folders are taken; anything else (virtual items, text) has no path and is left out.
        IReadOnlyList<IStorageItem>? items = e.DataTransfer.TryGetFiles();
        if (items is null)
        {
            return;
        }

        List<string> paths = [];
        foreach (IStorageItem item in items)
        {
            if (item.TryGetLocalPath() is { Length: > 0 } path)
            {
                paths.Add(path);
            }

            item.Dispose();
        }

        try
        {
            await viewModel.AddPathsAsync(paths);
        }
        catch (OperationCanceledException)
        {
            // The page was disposed while the files were added.
        }
    }

    // The drop zone (empty state) and the batch card (files listed) show the same "drop here" highlight.
    private void SetDragOver(bool isOver)
    {
        DropZone.Classes.Set("dragover", isOver);
        BatchCard.Classes.Set("dragover", isOver);
    }
}
