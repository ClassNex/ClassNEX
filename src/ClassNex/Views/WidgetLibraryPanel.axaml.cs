using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using ClassNex.Services;

namespace ClassNex.Views;

public partial class WidgetLibraryPanel : UserControl
{
    private static readonly DataFormat<string> WidgetTypeFormat = DataFormat.CreateStringApplicationFormat("ClassNEX.WidgetType");
    private (IPointer Pointer, Point Start, string Type)? _press;
    internal event Action<string?>? DragStateChanged;
    internal Func<PointerEventArgs, IDataTransfer, DragDropEffects, Task<DragDropEffects>> StartDrag { get; set; } = DragDrop.DoDragDropAsync;

    public WidgetLibraryPanel()
    {
        InitializeComponent();
        Gallery.ItemsSource = WidgetRegistry.CatalogTypes;
        void Filter() => Gallery.ItemsSource = WidgetRegistry.Filter(Search.Text, Category.SelectedIndex).ToArray();
        Search.TextChanged += (_, _) => Filter();
        Category.SelectionChanged += (_, _) => Filter();
        Gallery.AddHandler(PointerPressedEvent, OnPress, RoutingStrategies.Tunnel, true);
        Gallery.AddHandler(PointerMovedEvent, OnMove, RoutingStrategies.Tunnel, true);
        Gallery.AddHandler(PointerReleasedEvent, (_, _) => _press = null, RoutingStrategies.Tunnel, true);
    }

    public static string? ReadDragType(DragEventArgs args)
    {
        var type = args.DataTransfer.TryGetValue(WidgetTypeFormat);
        return type is not null && WidgetRegistry.CatalogTypes.Any(item => item.Type == type) ? type : null;
    }

    private static WidgetTypeInfo? ItemAt(object? source) =>
        (source as Visual)?.FindAncestorOfType<ListBoxItem>(includeSelf: true)?.DataContext as WidgetTypeInfo;

    private void ResizeTiles(object? sender, SizeChangedEventArgs e)
    {
        if (sender is WrapPanel panel && e.NewSize.Width > 0)
            panel.ItemWidth = e.NewSize.Width / Math.Max(1, Math.Round(e.NewSize.Width / 225));
    }

    private void OnPress(object? sender, PointerPressedEventArgs e)
    {
        Gallery.Classes.Set("touch", e.Pointer.Type == PointerType.Touch);
        _press = e.GetCurrentPoint(Gallery).Properties.IsLeftButtonPressed && ItemAt(e.Source) is { } item
            ? (e.Pointer, e.GetPosition(Gallery), item.Type) : null;
    }

    private async void OnMove(object? sender, PointerEventArgs e)
    {
        if (_press is not { } press || press.Pointer != e.Pointer || !e.GetCurrentPoint(Gallery).Properties.IsLeftButtonPressed) return;
        var delta = e.GetPosition(Gallery) - press.Start;
        if (Math.Abs(delta.X) < 3 && Math.Abs(delta.Y) < 3) return;
        _press = null;
        e.Handled = true;
        using var data = new DataTransfer();
        data.Add(DataTransferItem.Create(WidgetTypeFormat, press.Type));
        try
        {
            DragStateChanged?.Invoke(press.Type);
            var effect = await StartDrag(e, data, DragDropEffects.Copy);
            Search.Watermark = effect == DragDropEffects.None ? "未添加，请拖到组件行或容器内" : "搜索组件，拖到上方添加";
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) when (ex is InvalidOperationException or System.Runtime.InteropServices.COMException)
        {
            Search.Watermark = "拖动未完成，请重试";
            System.Diagnostics.Trace.TraceWarning("Widget drag: {0}", ex.Message);
        }
        finally { DragStateChanged?.Invoke(null); }
    }
}
