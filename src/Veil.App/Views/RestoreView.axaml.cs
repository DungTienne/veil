using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Platform.Storage;
using Veil.App.ViewModels.Restore;

namespace Veil.App.Views;

/// <summary>
/// The restore page. All logic is in the view model; this class only does what needs the UI framework: starts the page when it is
/// shown and receives the files dropped on it.
/// </summary>
public sealed partial class RestoreView : UserControl
{
    /// <summary>Initializes the page.</summary>
    public RestoreView()
    {
        InitializeComponent();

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

        if (DataContext is RestoreViewModel viewModel)
        {
            _ = InitializeAsync(viewModel);
        }
    }

    /// <inheritdoc />
    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);

        SetDragOver(false);
    }

    private static async Task InitializeAsync(RestoreViewModel viewModel)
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

        if (DataContext is not RestoreViewModel viewModel)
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

    // The drop zone (no file listed) and the batch card (files listed) show the same "drop here" highlight.
    private void SetDragOver(bool isOver)
    {
        DropZone.Classes.Set("dragover", isOver);
        BatchCard.Classes.Set("dragover", isOver);
    }
}
