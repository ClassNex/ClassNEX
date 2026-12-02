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
    public event Action<string>? AddRequested;
    internal event Action<bool>? DragStateChanged;
    internal Func<PointerEventArgs, IDataTransfer, DragDropEffects, Task<DragDropEffects>> StartDrag { get; set; } = DragDrop.DoDragDropAsync;

    public WidgetLibraryPanel() : this(false) { }

    public WidgetLibraryPanel(bool targetRow)
    {
        InitializeComponent();
        Gallery.ItemsSource = WidgetRegistry.CatalogTypes;
        Hint.Text = targetRow ? "选择要添加的组件，或将组件拖动到主界面上即可添加组件。" : "将组件拖动到主界面上即可添加组件。";
        AddSelection.IsVisible = targetRow;
        Gallery.SelectionChanged += (_, _) => AddSelection.IsEnabled = Gallery.SelectedItem is WidgetTypeInfo;
        Gallery.AddHandler(PointerPressedEvent, OnPress, RoutingStrategies.Tunnel, true);
        Gallery.AddHandler(PointerMovedEvent, OnMove, RoutingStrategies.Tunnel, true);
        Gallery.AddHandler(PointerReleasedEvent, (_, _) => _press = null, RoutingStrategies.Tunnel, true);
        Gallery.DoubleTapped += (_, e) => { if (ItemAt(e.Source) is { } item) { _press = null; e.Handled = true; AddRequested?.Invoke(item.Type); } };
        Gallery.KeyDown += (_, e) => { if (e.Key == Key.Enter && Gallery.SelectedItem is WidgetTypeInfo) { e.Handled = true; AddSelected(this, e); } };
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
            DragStateChanged?.Invoke(true);
            await StartDrag(e, data, DragDropEffects.Copy);
        }
        finally { DragStateChanged?.Invoke(false); }
    }

    private void AddSelected(object? sender, RoutedEventArgs args)
    {
        if (Gallery.SelectedItem is WidgetTypeInfo item) AddRequested?.Invoke(item.Type);
    }
}
