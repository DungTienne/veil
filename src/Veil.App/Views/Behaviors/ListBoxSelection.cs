using System.Collections;
using System.Collections.Specialized;
using Avalonia;
using Avalonia.Controls;

namespace Veil.App.Views.Behaviors;

/// <summary>
/// Attached property that keeps the selected items of a <see cref="ListBox"/> and a collection of the view model the same.
/// <c>SelectedItems</c> of a list box cannot be bound; with this the view model sees every selected row (Ctrl or Shift
/// click) without any code-behind. Display plumbing only: no logic about what the items are.
/// </summary>
public sealed class ListBoxSelection : AvaloniaObject
{
    /// <summary>Identifies the SelectedItems attached property: the collection that mirrors the selection.</summary>
    public static readonly AttachedProperty<IList?> SelectedItemsProperty =
        AvaloniaProperty.RegisterAttached<ListBoxSelection, ListBox, IList?>("SelectedItems");

    private static readonly AttachedProperty<Link?> _linkProperty =
        AvaloniaProperty.RegisterAttached<ListBoxSelection, ListBox, Link?>("Link");

    static ListBoxSelection() => SelectedItemsProperty.Changed.AddClassHandler<ListBox>(OnSelectedItemsChanged);

    /// <summary>Gets the collection that mirrors the selection of a list box.</summary>
    /// <param name="element">The list box.</param>
    public static IList? GetSelectedItems(ListBox element)
    {
        ArgumentNullException.ThrowIfNull(element);
        return element.GetValue(SelectedItemsProperty);
    }

    /// <summary>Sets the collection that mirrors the selection of a list box.</summary>
    /// <param name="element">The list box.</param>
    /// <param name="value">The collection; it should be an <see cref="INotifyCollectionChanged"/> to follow the view model.</param>
    public static void SetSelectedItems(ListBox element, IList? value)
    {
        ArgumentNullException.ThrowIfNull(element);
        element.SetValue(SelectedItemsProperty, value);
    }

    private static void OnSelectedItemsChanged(ListBox listBox, AvaloniaPropertyChangedEventArgs e)
    {
        listBox.GetValue(_linkProperty)?.Dispose();
        listBox.SetValue(_linkProperty, e.NewValue is IList target ? new Link(listBox, target) : null);
    }

    // One link per list box: forwards the changes of the selection to the collection and back.
    private sealed class Link : IDisposable
    {
        private readonly ListBox _listBox;
        private readonly IList _target;
        private bool _isSyncing;

        public Link(ListBox listBox, IList target)
        {
            _listBox = listBox;
            _target = target;
            _listBox.SelectionChanged += OnListBoxSelectionChanged;
            if (_target is INotifyCollectionChanged notify)
            {
                notify.CollectionChanged += OnTargetChanged;
            }

            CopyListBoxToTarget();
        }

        public void Dispose()
        {
            _listBox.SelectionChanged -= OnListBoxSelectionChanged;
            if (_target is INotifyCollectionChanged notify)
            {
                notify.CollectionChanged -= OnTargetChanged;
            }
        }

        private void OnListBoxSelectionChanged(object? sender, SelectionChangedEventArgs e)
        {
            if (_isSyncing)
            {
                return;
            }

            _isSyncing = true;
            try
            {
                foreach (object? removed in e.RemovedItems)
                {
                    if (removed is not null)
                    {
                        _target.Remove(removed);
                    }
                }

                foreach (object? added in e.AddedItems)
                {
                    if (added is not null && !_target.Contains(added))
                    {
                        _target.Add(added);
                    }
                }
            }
            finally
            {
                _isSyncing = false;
            }
        }

        // The view model changed the collection (it cleared it, or took rows out): the list box follows.
        private void OnTargetChanged(object? sender, NotifyCollectionChangedEventArgs e)
        {
            if (_isSyncing)
            {
                return;
            }

            _isSyncing = true;
            try
            {
                IList selected = _listBox.SelectedItems ?? new List<object>();
                if (e.Action == NotifyCollectionChangedAction.Reset || _target.Count == 0)
                {
                    selected.Clear();
                    return;
                }

                if (e.OldItems is { } removed)
                {
                    foreach (object? item in removed)
                    {
                        selected.Remove(item);
                    }
                }

                if (e.NewItems is { } added)
                {
                    foreach (object? item in added)
                    {
                        if (!selected.Contains(item))
                        {
                            selected.Add(item);
                        }
                    }
                }
            }
            finally
            {
                _isSyncing = false;
            }
        }

        private void CopyListBoxToTarget()
        {
            if (_listBox.SelectedItems is not { } selected)
            {
                return;
            }

            _isSyncing = true;
            try
            {
                _target.Clear();
                foreach (object? item in selected)
                {
                    if (item is not null)
                    {
                        _target.Add(item);
                    }
                }
            }
            finally
            {
                _isSyncing = false;
            }
        }
    }
}
