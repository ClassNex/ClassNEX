using ClassNex.Models;
using ClassNex.Services;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Media;

namespace ClassNex.WinUI;

public sealed partial class NativeSettingsWindow
{
    private static Brush WidgetBrush(string key) => (Brush)Application.Current.Resources[key];

    private void AddChildStrip(List<WidgetConfig> roots, WidgetConfig parent, WidgetDrag drag)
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
        var surface = Target("WidgetChildren", "容器中的组件", new Grid { Background = _clearSurface, Height = 40 });
        Grid.SetRow(surface, 1); panel.Children.Add(surface);
        BuildWidgetStrip(drag, surface, roots, parent.Children?.ToArray() ?? [], parent, 0);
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

    private void BuildWidgetStrip(WidgetDrag drag, Grid surface, List<WidgetConfig> roots, WidgetConfig[] members, WidgetConfig? parent, int row,
        Action<int, bool>? moveRow = null)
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
            strip.Children.Add(WidgetStripItem(drag, roots, members[i], parent, start + i, members[i] == selected));

        void Leave() => guide.Visibility = Visibility.Collapsed;
        drag.Target(surface, (data, point, drop) =>
        {
            if (data.Row is int source)
            {
                if (moveRow == null) return;
                bool below = point.Y >= surface.ActualHeight / 2;
                if (drop) moveRow(source, below);
                else
                {
                    guide.Width = surface.ActualWidth; guide.Height = 3;
                    guide.Margin = new Thickness(0);
                    guide.VerticalAlignment = below ? VerticalAlignment.Bottom : VerticalAlignment.Top;
                    guide.Visibility = Visibility.Visible;
                }
                return;
            }
            if (parent != null && data.Item != null && WidgetConfig.PathTo(roots, parent).Contains(data.Item)) return;
            var index = 0;
            var x = surface.ActualWidth / 2;
            foreach (var item in strip.Children.OfType<Grid>())
            {
                x = item.TransformToVisual(surface).TransformPoint(default).X;
                if (point.X <= x + item.ActualWidth / 2) break;
                x += item.ActualWidth;
                index++;
            }
            if (!drop)
            {
                guide.Width = 3; guide.Height = 30; guide.VerticalAlignment = VerticalAlignment.Center;
                guide.Margin = new Thickness(Math.Clamp(x, 0, Math.Max(0, surface.ActualWidth - 3)), 0, 0, 0);
                guide.Visibility = Visibility.Visible;
                return;
            }
            if (_closed || !WidgetConfig.InDisplayOrder(_bridge.ReadSettings().Widgets).SequenceEqual(roots)) return;
            if (parent != null && !(parent.Children ?? []).SequenceEqual(members)) return;
            var moving = data.Type is { } type ? NewCatalogItem(type) : data.Item;
            if (moving == null) return;
            CommitInputs();
            if (!WidgetDrop.Place(roots, moving, parent, start + index, row, data.Type != null)) return;
            SaveWidgetTree(roots, selected);
        }, Leave, inViewport: parent == null);
    }

    private Grid WidgetStripItem(WidgetDrag drag, List<WidgetConfig> roots, WidgetConfig item, WidgetConfig? parent, int index, bool selected)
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
            Content = label, IsChecked = selected, Background = _clearSurface, BorderThickness = new Thickness(0),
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
        drag.Source(chip, new(Item: item));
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
