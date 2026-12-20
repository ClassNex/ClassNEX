using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using ClassNex.Services;

namespace ClassNex.Views;

public partial class WidgetLibraryPanel : UserControl
{
    public WidgetLibraryPanel()
    {
        InitializeComponent();
        Gallery.AddHandler(PointerPressedEvent, (_, e) =>
        {
            var touch = e.Pointer.Type == PointerType.Touch;
            Gallery.Classes.Set("touch", touch);
            if (e.Source is not Control hit || touch && !hit.Classes.Contains("grip")) return;
            var tile = hit as ListBoxItem ?? hit.FindAncestorOfType<ListBoxItem>();
            if (tile?.DataContext is WidgetTypeInfo entry && TopLevel.GetTopLevel(this) is WidgetCanvasWindow editor &&
                editor.ArmDrag(tile, entry, e)) Gallery.SelectedItem = entry;
        }, RoutingStrategies.Tunnel);
        Gallery.ItemsSource = WidgetRegistry.CatalogTypes;
        void Filter() => Gallery.ItemsSource = WidgetRegistry.Filter(Search.Text, Category.SelectedIndex).ToArray();
        Search.TextChanged += (_, _) => Filter();
        Category.SelectionChanged += (_, _) => Filter();
    }

    private void ResizeTiles(object? sender, SizeChangedEventArgs e)
    {
        if (sender is WrapPanel panel && e.NewSize.Width > 0)
            panel.ItemWidth = e.NewSize.Width / Math.Max(1, Math.Round(e.NewSize.Width / 225));
    }
}
