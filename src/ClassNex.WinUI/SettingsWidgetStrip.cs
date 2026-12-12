using ClassNex.Models;
using ClassNex.Services;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Media;
using Windows.ApplicationModel.DataTransfer;

namespace ClassNex.WinUI;

public sealed partial class NativeSettingsWindow
{
    private static Brush WidgetBrush(string key) => (Brush)Application.Current.Resources[key];

    private void AddChildStrip(List<WidgetConfig> roots, WidgetConfig parent)
    {
        var path = WidgetConfig.PathTo(roots, parent);
        var panel = new Grid { Style = SettingSurface, Margin = new Thickness(12, 3, 12, 0) };
        panel.RowDefinitions.Add(new() { Height = GridLength.Auto }); panel.RowDefinitions.Add(new() { Height = GridLength.Auto });
        var label = new StackPanel { Orientation = Orientation.Horizontal, Height = 32, Margin = new Thickness(8, 0, 36, 0) };
        if (path.Length > 1) label.Children.Add(WidgetIconButton("WidgetChildBack", "返回上一层级", "\uE0C7", () => OpenContainer(path[^2])));
        var caption = Text("此组件的子组件");
        ToolTipService.SetToolTip(caption, string.Join(" › ", path.Select(w => WidgetRegistry.DisplayNameOf(w.Type))));
        label.Children.Add(caption); panel.Children.Add(label);
        var close = WidgetIconButton("WidgetChildrenClose", "关闭", "\uE671", () =>
        {
            CommitInputs(); _widgetContainer = null;
            if (_contentTrail.Count > 1) SelectWidget(path[0]); else RenderPage();
        });
        close.HorizontalAlignment = HorizontalAlignment.Right; panel.Children.Add(close);
        var surface = Target("WidgetChildren", "容器中的组件", new Grid { AllowDrop = true, Background = _clearSurface, Height = 40 });
        Grid.SetRow(surface, 1); panel.Children.Add(surface);
        BuildWidgetStrip(surface, roots, parent.Children?.ToArray() ?? [], parent, 0);
        _body.Children.Add(panel);
    }

    private void OpenContainer(WidgetConfig container)
    {
        CommitInputs();
        var path = WidgetConfig.PathTo(WidgetConfig.InDisplayOrder(_bridge.ReadSettings().Widgets).ToList(), container);
        if (path.Length == 0) return;
        _contentTrail.Clear(); _contentTrail.AddRange(path);
        _selectedRoot = path[0]; _widgetSelected = true; _widgetContainer = container;
        _widgetLibrary = true; _widgetAdvanced = false; RenderPage();
    }

    private void BuildWidgetStrip(Grid surface, List<WidgetConfig> roots, WidgetConfig[] members, WidgetConfig? parent, int row,
        string? rowFormat = null, Func<int?>? draggedRow = null, Action<int, bool>? moveRow = null)
    {
        var strip = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
        var scroll = new ScrollViewer { Content = strip, HorizontalScrollMode = ScrollMode.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            VerticalScrollMode = ScrollMode.Disabled, VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
            HorizontalContentAlignment = HorizontalAlignment.Center, IsTabStop = false };
        if (parent == null) Grid.SetColumn(scroll, 1);
        surface.Children.Add(scroll);
        var guide = new Border { Width = 3, Height = 30, Background = WidgetBrush("AccentFillColorDefaultBrush"), IsHitTestVisible = false,
            HorizontalAlignment = HorizontalAlignment.Left, Visibility = Visibility.Collapsed, CornerRadius = new CornerRadius(2) };
        Grid.SetColumnSpan(guide, 3); surface.Children.Add(guide);
        var start = parent == null && members.Length > 0 ? roots.IndexOf(members[0]) : 0;
        var selected = _widgetSelected ? _contentTrail.LastOrDefault() ?? _selectedRoot : null;
        for (int i = 0; i < members.Length; ++i)
            strip.Children.Add(WidgetStripItem(roots, members[i], parent, start + i, members[i] == selected));

        DataPackageOperation Operation(DragEventArgs e)
        {
            if (rowFormat != null && draggedRow?.Invoke() != null && e.DataView.Contains(rowFormat)) return DataPackageOperation.Move;
            if (e.DataView.Contains(WidgetTypeFormat)) return DataPackageOperation.Copy;
            if (!e.DataView.Contains(InstanceFormat) || _dragWidget == null || parent != null && WidgetConfig.PathTo(roots, parent).Contains(_dragWidget)) return DataPackageOperation.None;
            return DataPackageOperation.Move;
        }
        int Slot(DragEventArgs e)
        {
            int index = 0;
            foreach (var item in strip.Children.OfType<Grid>())
            {
                if (e.GetPosition(item).X <= item.ActualWidth / 2) break;
                index++;
            }
            return index;
        }
        surface.DragOver += (_, e) =>
        {
            var operation = Operation(e);
            if (operation == DataPackageOperation.None) return;
            var index = Slot(e);
            var x = surface.ActualWidth / 2;
            if (members.Length > 0)
            {
                var anchor = (Grid)strip.Children[Math.Min(index, members.Length - 1)];
                x = anchor.TransformToVisual(surface).TransformPoint(default).X + (index == members.Length ? anchor.ActualWidth : 0);
            }
            guide.Margin = new Thickness(Math.Clamp(x, 0, Math.Max(0, surface.ActualWidth - 3)), 0, 0, 0);
            guide.Visibility = Visibility.Visible;
            e.AcceptedOperation = operation; e.DragUIOverride.IsCaptionVisible = false; e.DragUIOverride.IsGlyphVisible = false; e.Handled = true;
        };
        surface.DragLeave += (_, _) => guide.Visibility = Visibility.Collapsed;
        surface.Drop += async (_, e) =>
        {
            guide.Visibility = Visibility.Collapsed;
            var operation = Operation(e);
            if (operation == DataPackageOperation.None) return;
            e.Handled = true;
            if (rowFormat != null && draggedRow?.Invoke() is int source && e.DataView.Contains(rowFormat))
            {
                e.AcceptedOperation = operation; moveRow!(source, e.GetPosition(surface).Y >= surface.ActualHeight / 2); return;
            }
            var at = start + Slot(e); var moving = _dragWidget; var hold = e.GetDeferral();
            try
            {
                var create = operation == DataPackageOperation.Copy;
                if (create)
                {
                    if (await e.DataView.GetDataAsync(WidgetTypeFormat) is not string type || WidgetRegistry.Find(type) == null) return;
                    moving = NewCatalogItem(type);
                }
                if (_closed || !surface.IsLoaded || moving == null || !WidgetConfig.InDisplayOrder(_bridge.ReadSettings().Widgets).SequenceEqual(roots)) return;
                if (parent != null && !(parent.Children ?? []).SequenceEqual(members)) return;
                CommitInputs();
                if (!WidgetDrop.Place(roots, moving, parent, at, row, create)) return;
                e.AcceptedOperation = operation;
                if (create) _catalogSelection = moving.Type;
                SaveWidgetTree(roots, selected);
            }
            catch (System.Runtime.InteropServices.COMException) { e.AcceptedOperation = DataPackageOperation.None; }
            finally { hold.Complete(); }
        };
    }

    private Grid WidgetStripItem(List<WidgetConfig> roots, WidgetConfig item, WidgetConfig? parent, int index, bool selected)
    {
        var name = WidgetRegistry.DisplayNameOf(item.Type);
        var tile = new Grid { CornerRadius = new CornerRadius(4), Height = 36, Margin = new Thickness(2, 0, 2, 0),
            Background = selected ? WidgetBrush("SubtleFillColorSecondaryBrush") : _clearSurface };
        var group = new StackPanel { Orientation = Orientation.Horizontal };
        tile.Children.Add(group);
        var label = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 2, VerticalAlignment = VerticalAlignment.Center };
        label.Children.Add(WidgetIcon(WidgetRegistry.GlyphOf(item.Type), 14)); label.Children.Add(Text(name));
        var chip = Target((parent == null ? "WidgetChip_" : "WidgetChild_") + index, name, new ToggleButton
        {
            Content = label, CanDrag = true, IsChecked = selected, Background = _clearSurface, BorderThickness = new Thickness(0),
            MinWidth = 0, Height = 36, Padding = new Thickness(8, 0, selected ? 2 : 8, 0), Opacity = item.IsEnabled ? 1 : .55
        });
        chip.Resources["ToggleButtonBackgroundChecked"] = _clearSurface;
        chip.Resources["ToggleButtonForegroundChecked"] = WidgetBrush("TextFillColorPrimaryBrush");
        group.Children.Add(chip);
        var siblings = parent?.Children ?? roots;
        bool Attached() => !_closed && tile.IsLoaded && siblings.Contains(item) && WidgetConfig.InDisplayOrder(_bridge.ReadSettings().Widgets).SequenceEqual(roots);
        void Remove()
        {
            if (!Attached()) return;
            CommitInputs(); siblings.Remove(item); Reindex(siblings); SaveWidgetTree(roots, null);
        }
        var menu = new MenuFlyout();
        void Command(string id, string title, string glyph, Action action, bool enabled = true)
        {
            var entry = WidgetMenuItem(id + index, title, () => { if (Attached()) { CommitInputs(); action(); } });
            entry.Icon = WidgetIcon(glyph, 16); entry.IsEnabled = enabled; menu.Items.Add(entry);
        }
        if (parent == null)
        {
            void MoveRow(int delta)
            {
                var rows = roots.GroupBy(w => w.Row).Select(g => g.ToList()).ToList();
                int from = rows.FindIndex(line => line.Contains(item));
                rows[from].Remove(item);
                var next = from + delta;
                if (next < 0) rows.Insert(0, [item]);
                else if (next == rows.Count) rows.Add([item]);
                else rows[next].Add(item);
                roots.Clear(); var row = 0;
                foreach (var line in rows.Where(line => line.Count != 0))
                {
                    foreach (var node in line) node.Row = row;
                    roots.AddRange(line); row++;
                }
                SaveWidgetTree(roots, item);
            }
            Command("WidgetPrev_", "向上移动一行", "\uE197", () => MoveRow(-1));
            Command("WidgetNext_", "向下移动一行", "\uE0CB", () => MoveRow(1));
            var destination = _widgetContainer;
            Command("WidgetInto_", "移动到选中的容器", "\uE280", () =>
            {
                if (destination != null && WidgetDrop.Place(roots, item, destination, destination.Children?.Count ?? 0, 0)) SaveWidgetTree(roots, item);
            }, destination != null && !WidgetConfig.PathTo(roots, destination).Contains(item));
        }
        else Command("WidgetOut_", "从容器组件移出", "\uE286", () =>
        {
            var root = WidgetConfig.PathTo(roots, parent).FirstOrDefault();
            if (root != null && WidgetDrop.Place(roots, item, null, roots.IndexOf(root) + 1, root.Row)) SaveWidgetTree(roots, item);
        });
        menu.Items.Add(new MenuFlyoutSeparator());
        var wrap = new MenuFlyoutSubItem { Text = "包裹到新容器", Icon = WidgetIcon("\uE27E", 16) };
        var count = WidgetTree(roots).Count();
        wrap.IsEnabled = count < WidgetConfig.MaxNodes;
        foreach (var type in WidgetRegistry.CatalogTypes.Where(t => WidgetRegistry.IsContainer(t.Type)))
        {
            var option = WidgetMenuItem("WidgetWrap_" + type.Type, type.DisplayName, () =>
            {
                if (!Attached()) return;
                CommitInputs();
                var container = new WidgetConfig { Type = type.Type, Order = item.Order, Row = item.Row, Children = [item] };
                var slot = siblings.IndexOf(item); siblings[slot] = container;
                if (!WidgetConfig.IsValidLayout(roots)) { siblings[slot] = item; return; }
                item.Order = item.Row = 0; _widgetContainer = container; _widgetLibrary = true; _widgetAdvanced = false;
                SaveWidgetTree(roots, container);
            });
            option.Icon = WidgetIcon(type.Glyph, 16); wrap.Items.Add(option);
        }
        menu.Items.Add(wrap);
        Command("WidgetDuplicate_", "创建副本", "\uEEB9", () =>
        {
            var copy = item.Copy(); siblings.Insert(siblings.IndexOf(item) + 1, copy); Reindex(siblings); SaveWidgetTree(roots, copy);
        }, count + WidgetTree(new[] { item }).Count() <= WidgetConfig.MaxNodes);
        chip.ContextFlyout = menu;
        _bindings.Add(_ => ToolTipService.SetToolTip(chip, item.Type == "text" && !string.IsNullOrWhiteSpace(item.Text) ? item.Text : name));
        chip.Checked += (_, _) => { if (Attached() && !selected) SelectWidget(item); };
        chip.Unchecked += (_, _) => { if (Attached() && selected) { chip.IsChecked = true; if (_widgetLibrary) SelectWidget(item); } };
        chip.DragStarting += (_, e) => { _dragWidget = item; e.AllowedOperations = DataPackageOperation.Move; e.Data.SetData(InstanceFormat, item.Type); };
        chip.DropCompleted += (_, _) => _dragWidget = null;
        if (!selected) return tile;
        tile.Children.Add(WidgetSelectionMark());
        var more = WidgetIconButton("WidgetOptions_" + index, "更多选项…", "\uEBAC"); more.Flyout = menu; group.Children.Add(more);
        if (WidgetRegistry.IsContainer(item.Type)) group.Children.Add(WidgetIconButton("WidgetOpenChildren", "查看子组件", "\uEC30", () => OpenContainer(item)));
        var remove = WidgetIconButton("WidgetRemove", "删除", "\uE61D", Remove);
        remove.Foreground = WidgetBrush("SystemFillColorCriticalBrush"); group.Children.Add(remove);
        return tile;
    }

    private static Border WidgetSelectionMark() => new() { Width = 3, Height = 16, CornerRadius = new CornerRadius(2),
        Background = WidgetBrush("AccentFillColorDefaultBrush"), HorizontalAlignment = HorizontalAlignment.Left, IsHitTestVisible = false };

    private void SaveWidgetTree(List<WidgetConfig> roots, WidgetConfig? select)
    {
        var path = select == null ? [] : WidgetConfig.PathTo(roots, select);
        _contentTrail.Clear(); _contentTrail.AddRange(path);
        _widgetSelected = path.Length > 0;
        _selectedRoot = path.FirstOrDefault();
        _widgetIndex = _selectedRoot == null ? 0 : roots.IndexOf(_selectedRoot);
        if (!_widgetSelected) { _widgetLibrary = true; _widgetAdvanced = false; }
        if (path.Length > 1 && select != _widgetContainer) _widgetContainer = path[^2];
        Reindex(roots); _widgetShape = "!";
        Edit(s => s.Widgets = roots);
    }
}
