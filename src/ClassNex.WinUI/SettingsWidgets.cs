using ClassNex.Models;
using ClassNex.Services;
using System.Collections.ObjectModel;
using System.Runtime.CompilerServices;
using System.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.ApplicationModel.DataTransfer;

namespace ClassNex.WinUI;

public sealed partial class NativeSettingsWindow
{
    private int _widgetIndex;
    private bool _widgetLibrary = true;
    private bool _widgetSelected;
    private bool _widgetAdvanced;
    private bool _widgetListView;
    private double _widgetStripHeight = 100;
    private WidgetConfig? _widgetContainer;
    private string? _catalogSelection;
    private const string WidgetTypeFormat = "ClassNEX.WidgetType";
    private const string InstanceFormat = "ClassNEX.WidgetInstance";
    private WidgetConfig? _dragWidget;
    private WidgetConfig? _selectedRoot;
    private static WidgetConfig NewCatalogItem(string type) => type switch
    {
        "schedule" => new() { Type = type, ExtraInfoType = 0, IsCountdownEnabled = true, TomorrowScheduleShowMode = 1 },
        "text" => new() { Type = type, Text = "", FontScale = 16 / 14.5, UseCustomFontColor = true, FontColor = "#FFFFFFFF" },
        _ => new() { Type = type }
    };
    private string _widgetShape = "";
    private static string WidgetShape(AppSettings s)
    {
        var text = new StringBuilder();
        int nodes = 0;
        void Observe(List<WidgetConfig> widgets, int depth)
        {
            foreach (var w in widgets)
            {
                if (++nodes > WidgetConfig.MaxNodes) return;
                text.Append(RuntimeHelpers.GetHashCode(w)).Append(':').Append(w.Row).Append(':').Append(w.Order).Append(':').Append(w.Type)
                    .Append(w.IsEnabled ? '+' : '-').Append(';');
                if (w.Children is not { Count: > 0 } children || depth >= WidgetConfig.MaxDepth) continue;
                text.Append('['); Observe(children, depth + 1); text.Append(']');
            }
        }
        Observe(s.Widgets, 1);
        return text.ToString();
    }
    private static void Reindex(List<WidgetConfig> list) { for (var i = 0; i < list.Count; ++i) list[i].Order = i; }

    public void SelectWidget(WidgetConfig instance)
    {
        var roots = WidgetConfig.InDisplayOrder(_bridge.ReadSettings().Widgets).ToList();
        var path = WidgetConfig.PathTo(roots, instance);
        if (path.Length == 0) return;
        SelectWidget(roots.IndexOf(path[0]), path);
    }

    public void SelectWidget(int index) => SelectWidget(index, []);

    private void SelectWidget(int index, WidgetConfig[] path)
    {
        CommitInputs();
        _contentTrail.Clear();
        _contentTrail.AddRange(path);
        _widgetIndex = index;
        _selectedRoot = WidgetConfig.InDisplayOrder(_bridge.ReadSettings().Widgets).ElementAtOrDefault(index);
        _widgetLibrary = false;
        _widgetSelected = true;
        if (path.Length > 1) _widgetContainer = path[^2];
        if (CurrentPageKey == "widget-layout") RenderPage();
    }

    private void ChangeWidgetLayout(Action<List<WidgetConfig>> change)
    {
        CommitInputs();
        Edit(s =>
        {
            var sorted = WidgetConfig.InDisplayOrder(s.Widgets).ToList();
            var previous = sorted.ElementAtOrDefault(_widgetIndex);
            change(sorted);
            if (previous != null && !sorted.Contains(previous)) { _widgetSelected = false; _widgetLibrary = true; _contentTrail.Clear(); }
            _selectedRoot = sorted.ElementAtOrDefault(_widgetIndex);
            Reindex(sorted); s.Widgets = sorted; _widgetShape = "!";
        });
    }

    private void WidgetLayoutPage(ScrollViewer outer)
    {
        var page = new Grid();
        page.RowDefinitions.Add(new() { Height = GridLength.Auto });
        page.RowDefinitions.Add(new());
        outer.Content = page;
        outer.HorizontalContentAlignment = HorizontalAlignment.Stretch;
        outer.VerticalContentAlignment = VerticalAlignment.Stretch;
        _body.Padding = new Thickness(0, 14, 0, 0);
        _body.HorizontalAlignment = HorizontalAlignment.Stretch;
        _body.Spacing = 0;
        var heading = (FrameworkElement)_body.Children[0];
        heading.Margin = new Thickness(12, 0, 12, 2);
        heading.MaxWidth = 960;
        heading.HorizontalAlignment = HorizontalAlignment.Stretch;
        page.Children.Add(_body);
        outer.SizeChanged += (_, e) => page.Height = Math.Max(1, e.NewSize.Height);
        _body.SizeChanged += (_, e) => page.MinHeight = e.NewSize.Height + 110;
        var settings = _bridge.ReadSettings();
        _widgetShape = WidgetShape(settings);
        _widgetIndex = Math.Clamp(_widgetIndex, 0, Math.Max(0, settings.Widgets.Count - 1));
        var sorted = WidgetConfig.InDisplayOrder(settings.Widgets).ToList();
        if (_widgetSelected && _selectedRoot != null)
        {
            var found = sorted.IndexOf(_selectedRoot);
            if (found >= 0) _widgetIndex = found;
            else { _widgetSelected = false; _widgetLibrary = true; _contentTrail.Clear(); }
        }
        if (_widgetContainer != null && !WidgetTree(sorted).Contains(_widgetContainer)) _widgetContainer = null;
        _dragWidget = null;
        var rows = sorted.Select(w => w.Row).Distinct().ToList();
        if (sorted.Count == 0) { _widgetLibrary = true; _widgetSelected = false; }
        var root = _widgetSelected ? sorted[_widgetIndex] : null;
        var current = root == null ? null : SelectedWidgetContent(root);
        AddWidgetPresetPicker();
        var master = new StackPanel();
        var viewport = Target("WidgetPreview", "当前主界面布局", new ScrollViewer
        {
            Content = master,
            Height = _widgetListView ? Math.Max(_widgetStripHeight, Math.Clamp(sorted.Count, 1, 4) * 40 + 8) : _widgetStripHeight,
            IsTabStop = false,
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            HorizontalScrollMode = ScrollMode.Disabled,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            VerticalScrollMode = ScrollMode.Auto,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            ContextFlyout = WidgetLayoutMenu()
        });
        _body.Children.Add(viewport);
        AddWidgetSplitter(viewport);
        void Add(string type, int row, int slot) => ChangeWidgetLayout(v =>
        {
            if (!v.SequenceEqual(sorted) || !WidgetDrop.Place(v, NewCatalogItem(type), null, slot, row, true)) return;
            _catalogSelection = type;
            _widgetIndex = _widgetSelected && _selectedRoot != null ? v.IndexOf(_selectedRoot) : slot;
        });
        if (!_widgetListView) AddWidgetRows(master, sorted);
        else
        {
            var entries = new ObservableCollection<ListViewItem>(sorted.Select((w, i) => new ListViewItem
            {
                Content = (rows.Count > 1 ? $"第 {rows.IndexOf(w.Row) + 1} 行 · " : "") + WidgetRegistry.DisplayNameOf(w.Type) + (w.IsEnabled ? "" : "（已隐藏）"),
                Tag = i,
                HorizontalContentAlignment = HorizontalAlignment.Stretch
            }));
            var list = Target("WidgetSelection", "桌面组件顺序", new ListView { ItemsSource = entries, CanDragItems = true, CanReorderItems = true, AllowDrop = true, SelectedIndex = sorted.Count == 0 ? -1 : _widgetIndex, MinHeight = 54 });
            bool dragging = false;
            int dragIndex = -1;
            list.DragItemsStarting += (_, e) => { dragging = true; dragIndex = e.Items.OfType<ListViewItem>().FirstOrDefault()?.Tag is int i ? i : list.SelectedIndex; };
            list.DragItemsCompleted += (_, _) =>
            {
                dragging = false;
                var indices = entries.Select(item => (int)item.Tag).ToArray();
                if (indices.SequenceEqual(Enumerable.Range(0, sorted.Count))) return;
                ChangeWidgetLayout(v =>
                {
                    if (!v.SequenceEqual(sorted) || v.Count != indices.Length) return;
                    var destination = Array.IndexOf(indices, dragIndex);
                    if (dragIndex >= 0 && destination >= 0) v[dragIndex].Row = v[destination].Row;
                    var reordered = indices.Select(i => v[i]).ToList();
                    _widgetIndex = Array.IndexOf(indices, _widgetIndex);
                    v.Clear(); v.AddRange(reordered);
                });
            };
            list.SelectionChanged += (_, _) => { if (!dragging && list.SelectedIndex >= 0 && (_widgetLibrary || list.SelectedIndex != _widgetIndex)) SelectWidget(list.SelectedIndex); };
            var listHost = new Grid();
            var marker = new Border
            {
                Height = 3,
                IsHitTestVisible = false,
                VerticalAlignment = VerticalAlignment.Top,
                Background = (Microsoft.UI.Xaml.Media.Brush)Application.Current.Resources["AccentFillColorDefaultBrush"],
                Visibility = Visibility.Collapsed
            };
            listHost.Children.Add(list); listHost.Children.Add(marker);
            (int Row, int Position, double Y) TargetSlot(DragEventArgs e)
            {
                for (var i = 0; i < sorted.Count; ++i)
                {
                    if (list.ContainerFromIndex(i) is not ListViewItem item) continue;
                    var y = e.GetPosition(item).Y;
                    if (y >= item.ActualHeight) continue;
                    var after = y >= item.ActualHeight / 2;
                    var top = item.TransformToVisual(listHost).TransformPoint(default).Y;
                    return (sorted[i].Row, i + (after ? 1 : 0), top + (after ? item.ActualHeight : 0));
                }
                return (sorted.LastOrDefault()?.Row ?? 0, sorted.Count, sorted.Count == 0 ? 0 : list.ActualHeight);
            }
            DataPackageOperation ExternalDrop(DragEventArgs e) => e.DataView.Contains(WidgetTypeFormat) ? DataPackageOperation.Copy :
                !dragging && _dragWidget != null && e.DataView.Contains(InstanceFormat) ? DataPackageOperation.Move : DataPackageOperation.None;
            list.DragOver += (_, e) =>
            {
                var operation = ExternalDrop(e);
                if (operation == DataPackageOperation.None) return;
                marker.Margin = new Thickness(0, Math.Clamp(TargetSlot(e).Y, 0, Math.Max(0, list.ActualHeight - 3)), 0, 0);
                marker.Visibility = Visibility.Visible;
                e.AcceptedOperation = operation; e.Handled = true;
            };
            list.DragLeave += (_, _) => marker.Visibility = Visibility.Collapsed;
            list.Drop += async (_, e) =>
            {
                marker.Visibility = Visibility.Collapsed;
                var operation = ExternalDrop(e);
                if (operation == DataPackageOperation.None) return;
                var (row, position, _) = TargetSlot(e);
                e.AcceptedOperation = operation;
                if (operation == DataPackageOperation.Move && _dragWidget is { } child)
                {
                    e.Handled = true;
                    ChangeWidgetLayout(items =>
                    {
                        if (!items.SequenceEqual(sorted) || !WidgetDrop.Place(items, child, null, position, row)) return;
                        _widgetIndex = items.IndexOf(child); _contentTrail.Clear(); _widgetLibrary = false; _widgetSelected = true; _widgetAdvanced = false;
                    });
                    return;
                }
                e.Handled = true; var deferral = e.GetDeferral();
                try
                {
                    if (await e.DataView.GetDataAsync(WidgetTypeFormat) is string type && !_closed && list.IsLoaded) Add(type, row, position);
                }
                finally { deferral.Complete(); }
            };
            master.Children.Add(listHost);
            list.Loaded += (_, _) =>
            {
                if (list.SelectedItem is ListViewItem selected)
                    selected.StartBringIntoView(new BringIntoViewOptions { AnimationDesired = false, VerticalAlignmentRatio = .5 });
            };
        }
        if (_widgetListView && sorted.Count > 0 && !_widgetLibrary)
        {
            var index = _widgetIndex; var actions = Target("WidgetActions", "组件操作", new StackPanel { Orientation = Orientation.Horizontal, Spacing = 2 }); _body.Children.Add(actions);
            void Tool(string id, string label, string glyph, bool enabled, Action action) { var b = ActionButton(id, label, action); b.Content = new FontIcon { Glyph = glyph, FontSize = 16 }; b.MinWidth = 32; b.Padding = new Thickness(5); b.IsEnabled = enabled; ToolTipService.SetToolTip(b, label); actions.Children.Add(b); }
            void Move(int offset) => ChangeWidgetLayout(v => { var w = v[index]; _widgetIndex = index + offset; w.Row = v[_widgetIndex].Row; v.RemoveAt(index); v.Insert(_widgetIndex, w); });
            Tool("WidgetUp", "上移", "\uE70E", index > 0, () => Move(-1)); Tool("WidgetDown", "下移", "\uE70D", index + 1 < sorted.Count, () => Move(1));
            Tool("WidgetCopy", "创建副本", "\uE8C8", WidgetTree(sorted).Count() + WidgetTree(new[] { sorted[index] }).Count() <= WidgetConfig.MaxNodes, () => ChangeWidgetLayout(v => { v.Insert(index + 1, v[index].Copy()); _widgetIndex = index + 1; }));
            Tool("WidgetRemove", "移除组件", "\uE74D", true, () => ChangeWidgetLayout(v => v.RemoveAt(index)));
        }
        if (_widgetContainer != null) AddChildStrip(sorted, _widgetContainer);
        var hasProperties = current != null && current.Type is not ("divider" or "group" or "stack");
        if (current == null || (!hasProperties && !_widgetAdvanced)) _widgetLibrary = true;
        var tabs = Target("WidgetLibrary", "组件库与设置", new SelectorBar { HorizontalAlignment = HorizontalAlignment.Left });
        var library = new SelectorBarItem { Text = "组件库" };
        var properties = new SelectorBarItem { Text = "组件设置" };
        var advanced = new SelectorBarItem { Text = "高级设置" };
        tabs.Items.Add(library);
        if (hasProperties) tabs.Items.Add(properties);
        if (current != null) tabs.Items.Add(advanced);
        tabs.SelectedItem = _widgetLibrary ? library : _widgetAdvanced ? advanced : properties;
        var header = new Grid { Margin = new Thickness(12, 0, 12, 0) };
        header.Children.Add(tabs);
        var tools = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
        header.Children.Add(tools);
        if (current != null) AddWidgetRuleShortcut(tools, current);
        var filters = WidgetIconButton("WidgetFilters", "搜索和筛选组件", "\uF18D");
        filters.Content = new FontIcon { Glyph = "\uE721", FontSize = 14 };
        tools.Children.Add(filters);
        header.SizeChanged += (_, e) =>
        {
            var inset = Math.Max(0, (e.NewSize.Width - 960) / 2);
            tabs.Margin = new Thickness(inset, -5, 0, -5);
            tools.Margin = new Thickness(0, e.NewSize.Width < 482 && current != null ? 36 : 0, 0, 0);
            tabs.VerticalAlignment = VerticalAlignment.Top;
        };
        _body.Children.Add(header);
        var content = Target("WidgetDetailScroll", "组件内容", new ScrollViewer
        {
            HorizontalContentAlignment = HorizontalAlignment.Stretch, HorizontalScrollMode = ScrollMode.Disabled,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            MinHeight = 110, IsTabStop = false, MaxWidth = 960, Margin = new Thickness(12, 0, 12, 0)
        });
        Grid.SetRow(content, 1); page.Children.Add(content);
        var permanent = _targets.Keys.ToHashSet();
        var bindingCount = _bindings.Count;
        void ShowTab()
        {
            _bindings.RemoveRange(bindingCount, _bindings.Count - bindingCount);
            _fieldCommits.Clear();
            foreach (var id in _targets.Keys.Where(id => !permanent.Contains(id)).ToArray())
            {
                _targets.Remove(id); _detailOwners.Remove(id);
            }
            filters.Visibility = _widgetLibrary ? Visibility.Visible : Visibility.Collapsed;
            var parent = _body;
            _body = new StackPanel { Spacing = 4, Padding = new Thickness(3, 0, 3, 16) };
            content.Content = _body;
            content.ChangeView(null, 0, null, true);
            try
            {
                if (_widgetLibrary || current == null) { AddWidgetCatalog(filters); return; }
                if (_widgetAdvanced) WidgetAppearance(_ => current);
                else WidgetContents(current, WidgetProperties);
                if (_widgetListView || _widgetAdvanced || current.Type != "text")
                {
                    Section("显示与排列");
                    WidgetVisibility(current);
                    if (current == root) Choice("WidgetRow", "所在行", rows.Select((_, i) => $"第 {i + 1} 行").Append("移到新的一行").ToArray(),
                        _ => rows.IndexOf(current.Row), (s, value) =>
                        {
                            if (value < 0 || value > rows.Count) return;
                            var moved = WidgetConfig.MoveToRowEnd(s.Widgets, current, value < rows.Count ? rows[value] : null);
                            if (moved >= 0) { _widgetIndex = moved; _widgetShape = "!"; }
                        });
                }
            }
            finally { _body = parent; }
        }
        ShowTab();
        tabs.SelectionChanged += (_, _) =>
        {
            if (tabs.SelectedItem == null || !tabs.IsLoaded || _targets.GetValueOrDefault("WidgetLibrary") != tabs) return;
            CommitInputs();
            _widgetLibrary = tabs.SelectedItem == library;
            _widgetAdvanced = tabs.SelectedItem == advanced;
            ShowTab(); RefreshSettings();
        };
    }

    private void WidgetVisibility(WidgetConfig current)
    {
        Switch("WidgetEnabled", "启用该组件", _ => current.IsEnabled, (_, v) => current.IsEnabled = v);
        Choice("WidgetDisplayWhen", "显示时段", ["始终显示", "仅上课时", "仅课间时", "仅活动时", "仅当天无课时"],
            _ => Enum.IsDefined(current.DisplayWhen) ? (int)current.DisplayWhen : 0, (_, v) => current.DisplayWhen = (WidgetDisplayWhen)v);
    }

    private void WidgetProperties(WidgetConfig instance)
    {
        WidgetConfig Get(AppSettings _) => instance;
        var type = instance.Type;
        switch (type)
        {
            case "text":
                var field = Field("WidgetText", "文本内容", s => Get(s).Text, (s, v) => Get(s).Text = v, detail: "要显示的文本。");
                field.AcceptsReturn = true; field.TextWrapping = TextWrapping.Wrap; field.MaxHeight = 152;
                ToolTipService.SetToolTip(field, "支持课程、时间等占位符。");
                WidgetInk(instance, "WidgetColorEnabled", "WidgetColor");
                break;
            case "clock":
                Switch("WidgetSeconds", "显示秒数", s => Get(s).ShowSeconds, (s, v) => Get(s).ShowSeconds = v);
                Switch("WidgetFlash", "闪动时间分隔符", s => Get(s).FlashTimeSeparator, (s, v) => Get(s).FlashTimeSeparator = v, "未显示秒数时生效。");
                break;
            case "schedule":
                WidgetScheduleOptions(instance);
                break;
            case "nextclass":
                Switch("WidgetShowNext", "显示下一节课", s => Get(s).ShowNextClass, (s, v) => Get(s).ShowNextClass = v);
                break;
            case "countdown":
                Field("WidgetCountdownName", "倒计时名称", s => Get(s).CountdownName, (s, v) => Get(s).CountdownName = v);
                Date("WidgetCountdownDate", "目标日期", s => Get(s).CountdownTarget, (s, v) => Get(s).CountdownTarget = v);
                Switch("WidgetCountdownAccent", "使用强调色", s => Get(s).UseCountdownAccent, (s, v) => Get(s).UseCountdownAccent = v);
                break;
        }
        if (type == "text")
        {
            var size = instance.FontScale * 14.5;
            Scale("WidgetFontScale", "字体大小", Math.Min(16, Math.Floor(size)), Math.Max(30, Math.Ceiling(size)), 1,
                _ => instance.FontScale * 14.5, (_, v) => instance.FontScale = v / 14.5, v => $"{v:0}", "修改要显示的文本的大小。");
        }
        else Scale("WidgetFontScale", "字体大小", .6, 2, .05, s => Get(s).FontScale, (s, v) => Get(s).FontScale = v, v => $"{v:0.00}×", "修改要显示的文本的大小。");
    }

    private async void ConfirmWidgetReset()
    {
        var dialog = new ContentDialog { XamlRoot = _shell.XamlRoot, Title = "恢复默认组件布局？", Content = "将用默认组件替换当前布局。你的课表与档案不会改变。", PrimaryButtonText = "恢复", CloseButtonText = "取消", DefaultButton = ContentDialogButton.Close };
        if (await dialog.ShowAsync() != ContentDialogResult.Primary || _closed) return;
        FlushSlider();
        _widgetIndex = 0;
        _widgetShape = "!";
        Edit(s => s.Widgets = AppSettings.CreateDefaultWidgets());
    }
}
