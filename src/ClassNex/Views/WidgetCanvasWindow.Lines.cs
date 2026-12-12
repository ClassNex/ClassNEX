using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.VisualTree;
using ClassNex.Models;
using ClassNex.Services;
using ClassNex.Styles;
using ClassNex.Widgets;

namespace ClassNex.Views;

public partial class WidgetCanvasWindow
{
    private sealed record Cell(Border Host, Panel Preview, TextBlock Placeholder, Border Commands);
    private readonly Dictionary<WidgetConfig, Cell> _cells = [];
    private readonly SortedDictionary<int, (Grid Host, Button Add)> _rows = [];
    private readonly SortedSet<int> _emptyRows = [];
    private int LastRow() => _rows.Count == 0 ? 0 : _rows.Keys.Last();
    private int NextRow()
    {
        var last = LastRow();
        if (last < int.MaxValue) return last + 1;
        return Enumerable.Range(0, _rows.Count + 1).First(n => !_rows.ContainsKey(n));
    }

    private bool _wasVertical;
    private void ApplyLineStyle()
    {
        var s = AppServices.Settings;
        Lines.Spacing = Math.Clamp(s.OverlayRowSpacing, 0, 80);
        foreach (var row in _rows.Values)
        {
            var surface = row.Host.Children.OfType<Border>().Single(b => b.Child is StackPanel);
            surface.Background = s.SplitOverlay ? Brushes.Transparent : CiPalette.WithOpacity(CiPalette.IslandSurfaceBrush(), Math.Clamp(s.BackgroundOpacity, 0, 1));
            surface.CornerRadius = new CornerRadius(Math.Clamp(s.OverlayCornerRadius ?? CiPalette.IslandCornerRadius, 0, 256));
        }
    }
    private void RebuildLines()
    {
        _wasVertical = VerticalFlow;
        _forceLayout = false; SelectionLayer.Children.Clear(); _cells.Clear(); _rows.Clear(); _presenters.Clear(); Lines.Children.Clear();
        ContainerBack.IsVisible = _container != null;
        NewLine.IsVisible = _container == null;
        if (_container != null)
        {
            var path = WidgetConfig.PathTo(AppServices.Settings.Widgets, _container);
            ContainerBack.Content = new TextBlock { Text = "‹  主组件栏  /  " + string.Join("  /  ", path.Select(w => WidgetRegistry.DisplayNameOf(w.Type))), TextTrimming = TextTrimming.CharacterEllipsis };
        }
        var configs = ActiveWidgets.Where(w => WidgetRegistry.Find(w.Type) != null).ToLookup(w => _container == null ? w.Row : 0);
        var order = _container == null ? configs.Select(g => g.Key).Concat(_emptyRows).Distinct().Order().ToList() : [0];
        if (order.Count == 0) order.Add(0);
        foreach (var row in order) Lines.Children.Add(BuildLine(row, configs[row]));
        if (_selected != null && !_cells.ContainsKey(_selected)) _selected = null;
        Select(_selected); ApplyLineStyle(); RefreshPreviews();
    }

    private Grid BuildLine(int index, IEnumerable<WidgetConfig> widgets)
    {
        var line = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,Auto"), MinHeight = 40, HorizontalAlignment = HorizontalAlignment.Center, Tag = index };
        var outline = new Rectangle { Stroke = Brush("ControlStrokeColorDefaultBrush", CiPalette.IslandBorderBrush()), StrokeThickness = 1.5, StrokeLineCap = PenLineCap.Round,
            StrokeJoin = PenLineJoin.Bevel, StrokeDashArray = [1, 1.5], Opacity = .75, IsHitTestVisible = false };
        Grid.SetColumnSpan(outline, 2); line.Children.Add(outline);
        var grip = new Border { Width = 18, Background = Brushes.Transparent, Child = Glyph("\uEE46", 18), Cursor = new Cursor(StandardCursorType.SizeNorthSouth), Tag = index, Focusable = true };
        AutomationProperties.SetName(grip, $"移动第 {_rows.Count + 1} 行"); ToolTip.SetTip(grip, "拖动以排列主界面行"); line.Children.Add(grip);
        if (_container == null) TrackDrag(grip, null, index);
        else grip.IsVisible = false;
        var body = new StackPanel { Orientation = VerticalFlow ? Orientation.Vertical : Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Spacing = 0 };
        var island = new Border { Background = CiPalette.WithOpacity(CiPalette.IslandSurfaceBrush(), Math.Clamp(AppServices.Settings.BackgroundOpacity, 0, 1)),
            CornerRadius = new CornerRadius(AppServices.Settings.OverlayCornerRadius ?? 8), MinHeight = 40, Child = body, Padding = new Thickness(6, 0) };
        Grid.SetColumn(island, 1); line.Children.Add(island);
        foreach (var config in widgets)
        {
            WidgetBase? view = config.Type switch { "date" => new CanvasDate { Config = config }, "schedule" => new CanvasSchedule { Config = config }, _ => WidgetFactory.Create(config) };
            if (view == null) continue;
            _presenters.Add((config, index, view)); view.ApplyPresentation(true);
            var cell = BuildCell(config, view); body.Children.Add(cell);
        }
        var add = new Button { Content = Glyph("\uE00D", 20), Height = 32, MinWidth = 36, Margin = new Thickness(12, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        AutomationProperties.SetName(add, "向此行添加组件"); ToolTip.SetTip(add, "添加组件");
        add.Click += (_, _) => ShowLibrary(index, add); body.Children.Add(add);
        _rows[index] = (line, add); WireDrop(line, () => (index, (WidgetConfig?)null, false));
        if (_container == null && !widgets.Any())
        {
            var remove = new MenuItem { Header = "删除空行" }; remove.Click += (_, _) => { _emptyRows.Remove(index); RebuildLines(); };
            grip.ContextMenu = new ContextMenu { Items = { remove } };
        }
        return line;
    }

    private Control BuildCell(WidgetConfig config, WidgetBase widget)
    {
        var title = WidgetRegistry.DisplayNameOf(config.Type);
        var cell = new Grid { Margin = new Thickness(6, 0), VerticalAlignment = VerticalAlignment.Center, ClipToBounds = false };
        var fallback = new TextBlock { Text = title, Opacity = .65, FontSize = 16, VerticalAlignment = VerticalAlignment.Center, IsVisible = false };
        var preview = new Panel { IsHitTestVisible = false, VerticalAlignment = VerticalAlignment.Center, Children = { widget.DisplayView, fallback } };
        var handle = new Border { Tag = config, Child = preview, MinHeight = 40, MinWidth = 22, Focusable = true, Background = Brushes.Transparent, CornerRadius = new CornerRadius(4) };
        AutomationProperties.SetName(handle, "拖动" + title); cell.Children.Add(handle);
        var actions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 2 };
        Button Action(string glyph, string label, Action<Button> run)
        {
            var b = new Button { Tag = config, Content = Glyph(glyph, 14), Padding = new Thickness(4, 2), MinWidth = 20, MinHeight = 20, Classes = { "editor-tool" } };
            AutomationProperties.SetName(b, label); ToolTip.SetTip(b, label); b.Click += (_, _) => run(b); actions.Children.Add(b); return b;
        }
        Action("\uEF27", "该组件的设置", b => OpenProperties(config, b));
        if (WidgetRegistry.IsContainer(config.Type))
        {
            Action("\uE00D", "进入容器", _ => SetContainer(config));
            handle.DoubleTapped += (_, e) => { SetContainer(config); e.Handled = true; };
        }
        Action("\uE61D", "删除该组件", _ => AppServices.Widgets.Remove(config));
        var more = Action("\uE671", "更多组件操作", b => { b.Flyout = MainWindow.BuildMoreFlyout(config, copy => _selected = copy); b.Flyout.ShowAt(b); });
        more.Content = Glyph("\uE832", 14);
        var commands = new Border { IsVisible = false, Child = actions, Background = Brush("CommandBarOverflowPresenterBackground", CiPalette.IslandSurfaceBrush()),
            BorderBrush = Brush("CommandBarOverflowPresenterBorderBrush", CiPalette.IslandBorderBrush()), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(4),
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Top };
        SelectionLayer.Children.Add(commands);
        commands.SizeChanged += (_, _) => PositionCommands();
        _cells[config] = new(handle, preview, fallback, commands);
        var row = _container == null ? config.Row : 0;
        TrackDrag(handle, config, row);
        handle.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Delete) AppServices.Widgets.Remove(config);
            else if (e.Key == Key.Enter) OpenProperties(config, handle);
            else if (e.Key is Key.Left or Key.Right && e.KeyModifiers.HasFlag(KeyModifiers.Control)) AppServices.Widgets.Move(config, e.Key == Key.Left ? -1 : 1);
            else return;
            e.Handled = true;
        };
        handle.GotFocus += (_, _) => Select(config);
        WireDrop(handle, () => (row, config, false));
        return cell;
    }

    private IBrush Brush(string key, IBrush fallback) => this.TryFindResource(key, ActualThemeVariant, out var value) && value is IBrush brush ? brush : fallback;
    private void Select(WidgetConfig? config)
    {
        _selected = config;
        foreach (var (item, cell) in _cells)
        {
            var selected = ReferenceEquals(item, config); cell.Commands.IsVisible = selected;
            cell.Host.Background = selected ? Brush("SubtleFillColorSecondaryBrush", CiPalette.ChipSurfaceBrush()) : Brushes.Transparent;
            if (cell.Host.Parent is Control parent) parent.ZIndex = selected ? 1 : 0;
        }
        PositionCommands();
    }
    private void PositionCommands()
    {
        if (_selected == null || !_cells.TryGetValue(_selected, out var cell) || !cell.Commands.IsVisible ||
            cell.Host.TranslatePoint(new Point(cell.Host.Bounds.Width / 2, 0), SelectionLayer) is not { } anchor) return;
        Canvas.SetLeft(cell.Commands, Math.Clamp(anchor.X - cell.Commands.Bounds.Width / 2, 0, Math.Max(0, SelectionLayer.Bounds.Width - cell.Commands.Bounds.Width)));
        Canvas.SetTop(cell.Commands, Math.Max(0, anchor.Y - cell.Commands.Bounds.Height - 2));
    }
    private void TrackDrag(Border handle, WidgetConfig? config, int row)
    {
        Point start = default; bool dragging = false;
        handle.PointerPressed += (_, e) =>
        {
            if (!e.GetCurrentPoint(handle).Properties.IsLeftButtonPressed) return;
            handle.Focus(); Select(config); start = e.GetPosition(Viewport); dragging = false; e.Pointer.Capture(handle); e.Handled = true;
        };
        handle.PointerMoved += (_, e) =>
        {
            if (e.Pointer.Captured != handle) return;
            var delta = e.GetPosition(Viewport) - start;
            if (!dragging && (Math.Abs(delta.X) > 3 || Math.Abs(delta.Y) > 3))
            {
                dragging = true; if (config != null) _cells[config].Commands.IsVisible = false; handle.Opacity = .5;
            }
            if (dragging && config != null)
            {
                _dragType = config.Type;
                var point = e.GetPosition(Viewport);
                var target = _cells.Values.FirstOrDefault(c => Hit(c.Host, point))?.Host;
                ShowDropHint(point, target);
            }
            e.Handled = true;
        };
        handle.PointerCaptureLost += (_, _) => { ClearDropHint(); dragging = false; handle.Opacity = config?.IsEnabled == false ? .55 : 1; Select(_selected); };
        handle.PointerReleased += (_, e) =>
        {
            if (e.Pointer.Captured != handle) return;
            var didDrag = dragging; var at = e.GetPosition(Viewport); e.Pointer.Capture(null); e.Handled = true;
            if (!didDrag) return;
            if (NewLine.IsVisible && Hit(NewLine, at) && config != null) { MoveWidget(config, NextRow(), null, false); return; }
            foreach (var (index, target) in _rows)
            {
                if (!Hit(target.Host, at)) continue;
                if (config == null) { MoveRow(row, index); return; }
                foreach (var (other, tile) in _cells)
                {
                    if ((_container == null && other.Row != index) || !Hit(tile.Host, at)) continue;
                    var local = Viewport.TranslatePoint(at, tile.Host)!.Value;
                    if (Inside(tile.Host, local)) { PutInside(config, other, false); return; }
                    MoveWidget(config, index, other, After(tile.Host, local)); return;
                }
                MoveWidget(config, index, null, false); return;
            }
        };
    }
    private bool Hit(Control target, Point at) => Viewport.TranslatePoint(at, target) is { } local && new Rect(target.Bounds.Size).Contains(local);

    private bool VerticalFlow => _container == null ? AppServices.Settings.Orientation == LayoutOrientation.Vertical : _container.Type == "stack";
    private bool After(Control target, Point point) => VerticalFlow ? point.Y >= target.Bounds.Height / 2 : point.X >= target.Bounds.Width / 2;
    private bool Inside(Control target, Point point) => target.Tag is WidgetConfig config && WidgetRegistry.IsContainer(config.Type) &&
        (VerticalFlow ? point.Y / target.Bounds.Height : point.X / target.Bounds.Width) is >= .28 and <= .72;
    private string? _dragType;
    private void ClearDropHint()
    {
        Insertion.IsVisible = DragPreview.IsVisible = false;
        DragPreview.Child = null; _dragType = null;
    }
    private void ShowDropHint(Point point, Control? target)
    {
        if (_dragType == null) return;
        DragPreview.Child ??= IconText(WidgetRegistry.GlyphOf(_dragType), WidgetRegistry.DisplayNameOf(_dragType));
        DragPreview.IsVisible = true;
        Canvas.SetLeft(DragPreview, point.X + 12); Canvas.SetTop(DragPreview, point.Y + 16);
        Insertion.IsVisible = target != null;
        if (target == null || target.TranslatePoint(default, Viewport) is not { } start || target.TranslatePoint(new Point(target.Bounds.Width, target.Bounds.Height), Viewport) is not { } end) return;
        var vertical = VerticalFlow;
        var local = Viewport.TranslatePoint(point, target)!.Value;
        var inside = Inside(target, local);
        var after = !inside && After(target, local);
        Insertion.Opacity = inside ? .32 : 1;
        Canvas.SetLeft(Insertion, !vertical && after ? end.X : start.X);
        Canvas.SetTop(Insertion, vertical && after ? end.Y : start.Y);
        Insertion.Width = vertical || inside ? end.X - start.X : 3;
        Insertion.Height = !vertical || inside ? end.Y - start.Y : 3;
    }

    private void WireDrop(Control target, Func<(int Row, WidgetConfig? Before, bool After)> location)
    {
        DragDrop.SetAllowDrop(target, true);
        target.AddHandler(DragDrop.DragOverEvent, (_, e) =>
        {
            if (WidgetLibraryPanel.ReadDragType(e) == null) return;
            ShowDropHint(e.GetPosition(Viewport), target);
            e.DragEffects = DragDropEffects.Copy; e.Handled = true;
        });
        target.AddHandler(DragDrop.DragLeaveEvent, (_, _) => Insertion.IsVisible = DragPreview.IsVisible = false);
        target.AddHandler(DragDrop.DropEvent, (_, e) =>
        {
            if (WidgetLibraryPanel.ReadDragType(e) is not { } type) return;
            var (row, other, after) = location();
            if (other != null) after = After(target, e.GetPosition(target));
            var accepted = other != null && Inside(target, e.GetPosition(target))
                ? PutInside(new WidgetConfig { Type = type }, other, true) : AddWidget(type, row, other, after);
            e.DragEffects = accepted ? DragDropEffects.Copy : DragDropEffects.None; e.Handled = true;
        });
    }
    private void MoveRow(int from, int to)
    {
        if (from == to || !_rows.ContainsKey(from) || !_rows.ContainsKey(to)) return;
        var original = _rows.Keys.ToArray(); var reordered = original.ToList(); reordered.Remove(from); reordered.Insert(Array.IndexOf(original, to), from);
        var map = reordered.Select((id, i) => (id, Row: original[i])).ToDictionary(x => x.id, x => x.Row);
        var empty = _emptyRows.Select(r => map.GetValueOrDefault(r, r)).ToArray(); _emptyRows.Clear(); _emptyRows.UnionWith(empty);
        foreach (var item in AppServices.Settings.Widgets) if (map.TryGetValue(item.Row, out var dest)) item.Row = dest;
        _forceLayout = true; Commit(WidgetConfig.InDisplayOrder(AppServices.Settings.Widgets).ToList());
    }
    private bool PutInside(WidgetConfig item, WidgetConfig destination, bool create)
    {
        var roots = WidgetConfig.InDisplayOrder(AppServices.Settings.Widgets).ToList();
        if (!WidgetDrop.Place(roots, item, destination, destination.Children?.Count ?? 0, 0, create)) return false;
        Commit(roots);
        SetContainer(destination, item);
        return true;
    }
    private bool AddWidget(string type, int row, WidgetConfig? other, bool after)
    {
        var item = new WidgetConfig { Type = type, Row = row };
        return Place(item, row, other, after, true);
    }
    private void MoveWidget(WidgetConfig item, int row, WidgetConfig? other, bool after) => Place(item, row, other, after, false);
    private bool Place(WidgetConfig item, int row, WidgetConfig? other, bool after, bool add)
    {
        var sorted = WidgetConfig.InDisplayOrder(AppServices.Settings.Widgets).ToList();
        var peers = _container == null ? sorted : _container.Children ?? [];
        if (item == other || other != null && !peers.Contains(other)) return false;
        var index = other != null ? peers.IndexOf(other) + (after ? 1 : 0) : _container != null ? peers.Count : peers.FindLastIndex(w => w.Row <= row) + 1;
        if (!WidgetDrop.Place(sorted, item, _container, index, row, add)) return false;
        if (_container == null) _emptyRows.Remove(row);
        _selected = item;
        Commit(sorted);
        return true;
    }
    private static void Commit(List<WidgetConfig> sorted)
    {
        for (var i = 0; i < sorted.Count; i++) sorted[i].Order = i;
        AppServices.Settings.Widgets = sorted; AppServices.Widgets.Save();
    }
}
