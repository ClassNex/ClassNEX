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
    private double _widgetStripHeight = 64;
    private const string WidgetTypeFormat = "ClassNEX.WidgetType";
    private const string InstanceFormat = "ClassNEX.WidgetInstance";
    private WidgetConfig? _dragWidget;
    private WidgetConfig? _selectedRoot;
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
        _widgetAdvanced = false;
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

    private void WidgetLayoutPage()
    {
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
        _dragWidget = null;
        var rows = sorted.Select(w => w.Row).Distinct().ToList();
        if (sorted.Count == 0) { _widgetLibrary = true; _widgetSelected = false; }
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
        void Add(string type, int row, int? before = null) => ChangeWidgetLayout(v =>
        {
            var slot = before ?? (v.FindLastIndex(w => w.Row == row) + 1);
            if (!v.SequenceEqual(sorted) || !WidgetDrop.Place(v, new() { Type = type }, null, slot, row, true)) return;
            _contentTrail.Clear();
            _widgetIndex = slot; _widgetLibrary = false; _widgetSelected = true; _widgetAdvanced = false;
        });
        if (!_widgetListView) AddWidgetRows(master, sorted, Add);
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
        var tabs = Target("WidgetLibrary", "组件库与设置", new SelectorBar { HorizontalAlignment = HorizontalAlignment.Stretch });
        var library = new SelectorBarItem { Text = "组件库" }; var properties = new SelectorBarItem { Text = "组件设置" }; var advanced = new SelectorBarItem { Text = "高级设置" };
        tabs.Items.Add(library);
        if (_widgetSelected) { tabs.Items.Add(properties); tabs.Items.Add(advanced); }
        tabs.SelectedItem = _widgetLibrary ? library : _widgetAdvanced ? advanced : properties;
        tabs.SelectionChanged += (_, _) =>
        {
            if (tabs.SelectedItem == null || !tabs.IsLoaded) return;
            CommitInputs(); _widgetLibrary = tabs.SelectedItem == library; _widgetAdvanced = tabs.SelectedItem == advanced; RenderPage();
        };
        _body.Children.Add(tabs);
        if (_widgetLibrary) { AddWidgetCatalog(); return; }
        var chosen = _widgetIndex;
        var root = _selectedRoot = sorted[chosen];
        var current = SelectedWidgetContent(root);
        var parent = _body;
        var split = new Grid { ColumnSpacing = 16, RowSpacing = 8 };
        split.ColumnDefinitions.Add(new() { Width = GridLength.Auto }); split.ColumnDefinitions.Add(new());
        split.RowDefinitions.Add(new() { Height = GridLength.Auto }); split.RowDefinitions.Add(new() { Height = GridLength.Auto });
        var catalog = new StackPanel { Spacing = 6 };
        var sidebar = new ScrollViewer
        {
            Content = catalog,
            MaxHeight = 420,
            VerticalAlignment = VerticalAlignment.Top,
            HorizontalScrollMode = ScrollMode.Disabled,
            HorizontalContentAlignment = HorizontalAlignment.Stretch
        };
        var inspector = new StackPanel { Spacing = 4 };
        split.Children.Add(sidebar); split.Children.Add(inspector); parent.Children.Add(split);
        void ArrangeInspector(double width)
        {
            var wide = width >= 800;
            sidebar.Width = wide ? 264 : double.NaN;
            sidebar.MaxHeight = wide ? 420 : 205;
            sidebar.Visibility = wide || WidgetRegistry.IsContainer(current.Type) && !_widgetAdvanced ? Visibility.Visible : Visibility.Collapsed;
            Grid.SetColumn(sidebar, wide ? 0 : 1); Grid.SetRow(sidebar, wide ? 0 : 1);
            Grid.SetColumn(inspector, 1);
        }
        split.SizeChanged += (_, e) => ArrangeInspector(e.NewSize.Width); ArrangeInspector(parent.ActualWidth);
        _body = catalog; AddWidgetCatalog(); _body = inspector;
        try
        {
            Section(WidgetRegistry.DisplayNameOf(current.Type));
            if (_widgetAdvanced) { WidgetAppearance(_ => current); return; }
            var destinations = rows.Select((_, i) => $"第 {i + 1} 行").Append("移到新的一行").ToArray();
            if (current == root) Choice("WidgetRow", "所在行", destinations,
                _ => rows.IndexOf(root.Row),
                (s, value) =>
                {
                    if (value < 0 || value > rows.Count) return;
                    var moved = WidgetConfig.MoveToRowEnd(s.Widgets, sorted[chosen], value < rows.Count ? rows[value] : null);
                    if (moved >= 0) { _widgetIndex = moved; _widgetShape = "!"; }
                });
            WidgetContents(sorted[chosen], WidgetProperties);
        }
        finally { _body = parent; }
    }

    private void WidgetProperties(WidgetConfig instance)
    {
        WidgetConfig Get(AppSettings _) => instance;
        var type = instance.Type;
        Switch("WidgetEnabled", "启用该组件", s => Get(s).IsEnabled, (s, v) => Get(s).IsEnabled = v);
        Choice("WidgetDisplayWhen", "显示时段", ["始终显示", "仅上课时", "仅课间时", "仅活动时", "仅当天无课时"],
            s => Enum.IsDefined(Get(s).DisplayWhen) ? (int)Get(s).DisplayWhen : 0, (s, v) => Get(s).DisplayWhen = (WidgetDisplayWhen)v);
        Scale("WidgetFontScale", "组件字号", .6, 2, .05, s => Get(s).FontScale, (s, v) => Get(s).FontScale = v, v => $"{v:0.00}×");
        switch (type)
        {
            case "text":
                Field("WidgetText", "文本内容", s => Get(s).Text, (s, v) => Get(s).Text = v, true, "支持文本组件的课程、时间等占位符。");
                Switch("WidgetColorEnabled", "自定义字体颜色", s => Get(s).UseCustomFontColor, (s, v) => Get(s).UseCustomFontColor = v);
                string?[] colors = [null, "#FFFFFFFF", "#FFC8C8C8", "#FF000000", "#FF4CC2FF", "#FF7FFFD4", "#FF6CCB5F", "#FFF4EF74", "#FFF7A501", "#FFE81123", "#FF8B5CF6"];
                Choice("WidgetColor", "字体颜色", ["跟随主题", "白色", "浅灰", "黑色", "强调色", "青色", "绿色", "黄色", "橙色", "红色", "紫色"],
                    s => Array.IndexOf(colors, Get(s).FontColor), (s, v) => Get(s).FontColor = colors[v]);
                break;
            case "clock":
                Switch("WidgetSeconds", "显示秒数", s => Get(s).ShowSeconds, (s, v) => Get(s).ShowSeconds = v);
                Switch("WidgetFlash", "闪动时间分隔符", s => Get(s).FlashTimeSeparator, (s, v) => Get(s).FlashTimeSeparator = v, "未显示秒数时生效。");
                break;
            case "schedule":
                Switch("WidgetFade", "淡化上过的课程", s => Get(s).FadeCompletedClasses, (s, v) => Get(s).FadeCompletedClasses = v);
                Switch("WidgetHideFinished", "隐藏已结束的课程", s => Get(s).HideFinishedClass, (s, v) => Get(s).HideFinishedClass = v);
                Switch("WidgetCurrentOnly", "上课时只显示当前课程", s => Get(s).ShowCurrentLessonOnlyOnClass, (s, v) => Get(s).ShowCurrentLessonOnlyOnClass = v);
                Switch("WidgetTimeDetails", "显示剩余时间", s => Get(s).ShowTimeDetails, (s, v) => Get(s).ShowTimeDetails = v);
                Number("WidgetCountdownSeconds", "倒计时胶囊提前秒数", 0, 86400, s => Get(s).CountdownSeconds, (s, v) => Get(s).CountdownSeconds = v, "设为 0 不显示胶囊。");
                Scale("WidgetSpacing", "课程表文本间距", .5, 1.5, .05, s => Get(s).ScheduleSpacing, (s, v) => Get(s).ScheduleSpacing = v, v => $"{v:0.00}×");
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
