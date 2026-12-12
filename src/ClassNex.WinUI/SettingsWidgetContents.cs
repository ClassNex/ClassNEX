using System.Text.Json;
using ClassNex.Models;
using ClassNex.Services;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.ApplicationModel.DataTransfer;
using Windows.Storage.Pickers;

namespace ClassNex.WinUI;

public sealed partial class NativeSettingsWindow
{
    private readonly List<WidgetConfig> _contentTrail = [];

    private WidgetConfig SelectedWidgetContent(WidgetConfig root)
    {
        if (_contentTrail.Count == 0 || !ReferenceEquals(root, _contentTrail[0]))
        {
            _contentTrail.Clear(); _contentTrail.Add(root);
        }
        for (var i = 1; i < _contentTrail.Count; i++)
            if (_contentTrail[i - 1].Children?.Contains(_contentTrail[i]) != true)
            {
                _contentTrail.RemoveRange(i, _contentTrail.Count - i); break;
            }
        return _contentTrail[^1];
    }

    private static IEnumerable<WidgetConfig> WidgetTree(IEnumerable<WidgetConfig> roots)
    {
        var pending = new Stack<WidgetConfig>(roots);
        var visited = new HashSet<WidgetConfig>();
        while (pending.TryPop(out var widget) && visited.Count < WidgetConfig.MaxNodes)
        {
            if (widget is null || !visited.Add(widget)) continue;
            yield return widget;
            if (widget.Children is { } children) foreach (var child in children) pending.Push(child);
        }
    }

    private void WidgetContents(WidgetConfig root, Action<WidgetConfig> properties)
    {
        var current = SelectedWidgetContent(root);
        if (_contentTrail.Count > 1)
        {
            var back = ActionButton("WidgetChildBack", "返回上一级", () =>
            {
                CommitInputs(); _contentTrail.RemoveAt(_contentTrail.Count - 1); RenderPage();
            });
            Row(string.Join(" › ", _contentTrail.Select(w => WidgetRegistry.DisplayNameOf(w.Type))), "", back);
        }
        if (WidgetRegistry.IsContainer(current.Type)) Children();
        if (current.Type == "weather") Weather();
        properties(current);
        if (current.Type == "carousel")
        {
            Number("WidgetSlideSeconds", "轮播间隔（秒）", 1, 3600, _ => (int)Math.Round(current.Playback?.SlideSeconds ?? 15),
                (_, v) => current.Playback = (current.Playback ?? new()) with { SlideSeconds = v });
            Choice("WidgetSlideMode", "轮播方式", ["顺序", "随机", "往复"], _ => current.Playback?.SlideMode ?? 0,
                (_, v) => current.Playback = (current.Playback ?? new()) with { SlideMode = v });
            Switch("WidgetSlideAnimation", "切换动画", _ => current.Playback?.SlideAnimation == true,
                (_, v) => current.Playback = (current.Playback ?? new()) with { SlideAnimation = v });
        }
        else if (current.Type == "scroll")
        {
            Number("WidgetScrollSpeed", "滚动速度（像素／秒）", 1, 500, _ => (int)Math.Round(current.Playback?.ScrollSpeed ?? 40),
                (_, v) => current.Playback = (current.Playback ?? new()) with { ScrollSpeed = v });
            Number("WidgetScrollPause", "每轮停留（秒）", 0, 300, _ => (int)Math.Round(current.Playback?.ScrollPause ?? 10),
                (_, v) => current.Playback = (current.Playback ?? new()) with { ScrollPause = v });
        }

        bool Attached() => !_closed && CurrentPageKey == "widget-layout" && _bridge.ReadSettings().Widgets.Contains(root) && ReferenceEquals(SelectedWidgetContent(root), current);
        bool HasSpace(int count = 1) => WidgetTree(_bridge.ReadSettings().Widgets).Take(WidgetConfig.MaxNodes).Count() <= WidgetConfig.MaxNodes - count;
        void Change(Action<List<WidgetConfig>> update)
        {
            if (!Attached()) return;
            CommitInputs();
            Edit(_ =>
            {
                var children = current.Children ??= [];
                update(children); Reindex(children); _widgetShape = "!";
            });
        }
        void Children()
        {
            Section("子组件");
            var remaining = WidgetConfig.MaxNodes - WidgetTree(_bridge.ReadSettings().Widgets).Count();
            var strip = Target("WidgetChildren", "容器中的组件", new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4, AllowDrop = true });
            var scroller = new ScrollViewer { Content = strip, HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollMode = ScrollMode.Enabled, VerticalScrollBarVisibility = ScrollBarVisibility.Disabled, VerticalScrollMode = ScrollMode.Disabled };
            _body.Children.Add(new Border { Child = scroller, CornerRadius = new CornerRadius(6), Padding = new Thickness(6, 2, 6, 2),
                BorderThickness = new Thickness(1), BorderBrush = (Microsoft.UI.Xaml.Media.Brush)Application.Current.Resources["ControlStrokeColorDefaultBrush"] });
            var feedback = SettingCaption("拖到此处放入容器，拖回上方主界面行可移出。");
            _body.Children.Add(feedback);
            var vertical = current.Type == "stack";
            strip.Orientation = vertical ? Orientation.Vertical : Orientation.Horizontal;
            strip.Background = _clearSurface; strip.MinWidth = 160; strip.MinHeight = 42;
            scroller.HorizontalContentAlignment = HorizontalAlignment.Stretch;
            var hint = feedback.Text;
            int Slot(DragEventArgs e)
            {
                var i = 0;
                foreach (var button in strip.Children.OfType<Button>())
                {
                    var point = e.GetPosition(button);
                    if (vertical ? point.Y < button.ActualHeight / 2 : point.X < button.ActualWidth / 2) break;
                    i++;
                }
                return i;
            }
            DataPackageOperation Operation(DragEventArgs e) => e.DataView.Contains(WidgetTypeFormat) && remaining > 0 ? DataPackageOperation.Copy :
                e.DataView.Contains(InstanceFormat) && _dragWidget != null && !_contentTrail.Contains(_dragWidget) ? DataPackageOperation.Move : DataPackageOperation.None;
            strip.DragOver += (_, e) =>
            {
                e.AcceptedOperation = _contentTrail.Count >= WidgetConfig.MaxDepth ? DataPackageOperation.None : Operation(e);
                feedback.Text = e.AcceptedOperation == DataPackageOperation.None ? "不能放入自身、后代或已满的容器。" : $"放入第 {Slot(e) + 1} 个位置";
                e.Handled = true;
            };
            strip.DragLeave += (_, _) => feedback.Text = hint;
            strip.Drop += async (_, e) =>
            {
                var operation = Operation(e); e.Handled = true; feedback.Text = hint;
                if (operation == DataPackageOperation.None) return;
                var slot = Slot(e); var moving = _dragWidget; var hold = e.GetDeferral();
                try
                {
                    if (operation == DataPackageOperation.Copy && await e.DataView.GetDataAsync(WidgetTypeFormat) is string type) moving = new() { Type = type };
                    if (moving == null || !strip.IsLoaded || !Attached()) return;
                    CommitInputs();
                    Edit(s =>
                    {
                        var roots = WidgetConfig.InDisplayOrder(s.Widgets).ToList();
                        if (!WidgetDrop.Place(roots, moving, current, slot, 0, operation == DataPackageOperation.Copy))
                        { feedback.Text = "无法放入该位置，请检查容器层级和容量。"; return; }
                        s.Widgets = roots; _widgetIndex = roots.IndexOf(root); _contentTrail.Add(moving);
                        _widgetShape = "!"; e.AcceptedOperation = operation;
                    });
                }
                finally { hold.Complete(); }
            };
            foreach (var child in current.Children ?? [])
            {
                var slot = strip.Children.Count;
                var name = WidgetRegistry.DisplayNameOf(child.Type);
                var chip = ActionButton("WidgetChild_" + slot, name, () =>
                {
                    if (!Attached() || current.Children?.Contains(child) != true) return;
                    CommitInputs(); _contentTrail.Add(child); RenderPage();
                });
                var menu = new MenuFlyout();
                void Item(string title, bool enabled, Action action)
                {
                    var item = new MenuFlyoutItem { Text = title, IsEnabled = enabled };
                    item.Click += (_, _) => action(); menu.Items.Add(item);
                }
                void Move(int offset) => Change(children => { var i = children.IndexOf(child); if (i < 0 || i + offset < 0 || i + offset >= children.Count) return; children.RemoveAt(i); children.Insert(i + offset, child); });
                Item("向前移动", slot > 0, () => Move(-1)); Item("向后移动", slot + 1 < current.Children!.Count, () => Move(1));
                Item("移出此容器", true, () => Change(children =>
                {
                    if (!children.Remove(child)) return;
                    var siblings = _contentTrail.Count == 1 ? _bridge.ReadSettings().Widgets : _contentTrail[^2].Children!;
                    child.Row = current.Row;
                    var place = siblings.IndexOf(current); siblings.Insert(place + 1, child); Reindex(siblings);
                }));
                var subtreeSize = WidgetTree(new[] { child }).Count();
                Item("创建副本", remaining >= subtreeSize, () => Change(children => { if (HasSpace(WidgetTree(new[] { child }).Count()) && children.Contains(child)) { var copy = child.Copy(); children.Insert(children.IndexOf(child) + 1, copy); _contentTrail.Add(copy); } }));
                Item("移除组件", true, () => Change(children => children.Remove(child)));
                chip.ContextFlyout = menu; chip.CanDrag = true;
                chip.DragStarting += (_, e) => { _dragWidget = child; e.AllowedOperations = DataPackageOperation.Move; e.Data.SetData(InstanceFormat, child.Type); };
                chip.DropCompleted += (_, _) => _dragWidget = null;
                strip.Children.Add(chip);
            }
        }
        void Weather()
        {
            StatusRow("WidgetWeatherObservation", "气象观测", _ => current.Weather is { } w ? $"{w.Place} {w.Condition} {w.Celsius:0.#} · {w.ObservedAt.LocalDateTime:g}".Trim() : "未导入");
            ActionRow("WidgetWeatherImport", "气象资料", "导入…", () => RunUserAction(async () =>
            {
                var picker = new FileOpenPicker(); picker.FileTypeFilter.Add(".json");
                WinRT.Interop.InitializeWithWindow.Initialize(picker, WinRT.Interop.WindowNative.GetWindowHandle(this));
                if (await picker.PickSingleFileAsync() is not { } file) return;
                WidgetWeatherReport report;
                try { report = await Task.Run(() => WidgetWeatherReport.ReadClassIslandFile(file.Path)); }
                catch (Exception ex) when (ex is InvalidDataException or JsonException) { throw new IOException("无法导入这份气象观测：" + ex.Message, ex); }
                if (Attached()) Edit(_ => current.Weather = report);
            }), "读取 ClassIsland 设置中已有的观测和预警；不定位、不联网，也不会自动更新。");
        }
    }
}
