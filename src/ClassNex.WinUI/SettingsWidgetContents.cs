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

    private void WidgetContents(WidgetConfig current, Action<WidgetConfig> properties)
    {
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
                if (!_closed && WidgetTree(_bridge.ReadSettings().Widgets).Contains(current)) Edit(_ => current.Weather = report);
            }), "读取 ClassIsland 设置中已有的观测和预警；不定位、不联网，也不会自动更新。");
        }
    }
}
