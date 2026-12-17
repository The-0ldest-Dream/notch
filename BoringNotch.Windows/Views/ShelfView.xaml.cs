using System;
using System.Collections.Specialized;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace BoringNotch;

public partial class ShelfView : UserControl
{
    private ShelfService _shelf = null!;
    private AppSettings _settings = null!;
    private Point _dragStart;
    private bool _dragPending;
    private ShelfItem? _dragItem;

    /// <summary>True while a file is being dragged out of the shelf (keeps the notch from closing).</summary>
    public bool IsDragging { get; private set; }

    public ShelfView()
    {
        InitializeComponent();
    }

    public void Init(ShelfService shelf, AppSettings settings)
    {
        _shelf = shelf;
        _settings = settings;
        Items.ItemsSource = shelf.Items;
        shelf.Items.CollectionChanged += OnItemsChanged;
        UpdateEmptyState();
    }

    private void OnItemsChanged(object? sender, NotifyCollectionChangedEventArgs e) => UpdateEmptyState();

    private void UpdateEmptyState()
    {
        bool empty = _shelf.Items.Count == 0;
        EmptyState.Visibility = empty ? Visibility.Visible : Visibility.Collapsed;
        ItemsScroll.Visibility = empty ? Visibility.Collapsed : Visibility.Visible;
    }

    private static ShelfItem? ItemOf(object sender) => (sender as FrameworkElement)?.DataContext as ShelfItem;

    private void Scroll_Wheel(object sender, MouseWheelEventArgs e)
    {
        // vertical wheel scrolls the shelf sideways
        ItemsScroll.ScrollToHorizontalOffset(ItemsScroll.HorizontalOffset - e.Delta);
        e.Handled = true;
    }

    // ------------------------------------------------------------ click & drag
    private void Tile_Down(object sender, MouseButtonEventArgs e)
    {
        _dragStart = e.GetPosition(this);
        _dragItem = ItemOf(sender);
        _dragPending = true;
    }

    private void Tile_Move(object sender, MouseEventArgs e)
    {
        if (!_dragPending || e.LeftButton != MouseButtonState.Pressed || _dragItem == null) return;

        var pos = e.GetPosition(this);
        if (Math.Abs(pos.X - _dragStart.X) < SystemParameters.MinimumHorizontalDragDistance &&
            Math.Abs(pos.Y - _dragStart.Y) < SystemParameters.MinimumVerticalDragDistance) return;

        _dragPending = false;
        var item = _dragItem;
        IsDragging = true;
        try
        {
            var data = new DataObject(DataFormats.FileDrop, new[] { item.Path });
            var allowed = _settings.CopyOnDrag
                ? DragDropEffects.Copy
                : DragDropEffects.Copy | DragDropEffects.Move | DragDropEffects.Link;
            var result = DragDrop.DoDragDrop((DependencyObject)sender, data, allowed);

            if (_settings.AutoRemoveShelfItems && result != DragDropEffects.None)
                _shelf.Remove(item);
        }
        catch (Exception ex)
        {
            Logger.Log(ex, "Dragging out of shelf");
        }
        finally
        {
            IsDragging = false;
        }
    }

    private void Tile_Up(object sender, MouseButtonEventArgs e)
    {
        if (!_dragPending) return; // it was a drag, not a click
        _dragPending = false;
        var item = ItemOf(sender);
        if (item != null) OpenItem(item);
    }

    private static void OpenItem(ShelfItem item)
    {
        try
        {
            Process.Start(new ProcessStartInfo(item.Path) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            Logger.Log(ex, "Opening shelf item");
        }
    }

    // -------------------------------------------------------------- menu items
    private static ShelfItem? MenuItemOf(object sender)
    {
        var mi = sender as MenuItem;
        var menu = mi?.Parent as ContextMenu;
        return (menu?.PlacementTarget as FrameworkElement)?.DataContext as ShelfItem;
    }

    private void Menu_Open(object sender, RoutedEventArgs e)
    {
        var item = MenuItemOf(sender);
        if (item != null) OpenItem(item);
    }

    private void Menu_Reveal(object sender, RoutedEventArgs e)
    {
        var item = MenuItemOf(sender);
        if (item == null) return;
        try
        {
            if (item.IsDirectory) Process.Start(new ProcessStartInfo(item.Path) { UseShellExecute = true });
            else Process.Start("explorer.exe", $"/select,\"{item.Path}\"");
        }
        catch (Exception ex)
        {
            Logger.Log(ex, "Reveal in explorer");
        }
    }

    private void Menu_Remove(object sender, RoutedEventArgs e)
    {
        var item = MenuItemOf(sender);
        if (item != null) _shelf.Remove(item);
    }

    private void Remove_Click(object sender, RoutedEventArgs e)
    {
        var item = ItemOf(sender);
        if (item != null) _shelf.Remove(item);
        e.Handled = true;
    }
}
