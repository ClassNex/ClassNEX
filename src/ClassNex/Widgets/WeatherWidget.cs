using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using ClassNex.Models;

namespace ClassNex.Widgets;

internal sealed class WeatherWidget : WidgetBase
{
    private readonly TextBlock _weather;
    private readonly TextBlock _source;
    private (WidgetWeatherReport? Report, double Font, bool Custom, string? Color, bool Stale)? _last;
    public override string Type => "weather";

    public WeatherWidget()
    {
        _weather = Text("", CiBody);
        _source = Text("", 11, White(.72));
        var panel = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, VerticalAlignment = VerticalAlignment.Center };
        panel.Children.Add(new TextBlock { Text = "\uF465", FontFamily = new FontFamily("avares://ClassNex/Assets/NotificationFonts/#FluentSystemIcons-Resizable"), FontSize = 20, VerticalAlignment = VerticalAlignment.Center });
        var labels = new StackPanel(); labels.Children.Add(_weather); labels.Children.Add(_source); panel.Children.Add(labels);
        View = panel;
    }

    public override void Refresh(WidgetContext ctx)
    {
        var report = Config.Weather;
        var stale = report != null && (new DateTimeOffset(ctx.Now) - report.ObservedAt).Duration() > TimeSpan.FromHours(3);
        var state = (report, Config.FontScale, Config.UseCustomFontColor, Config.FontColor, stale);
        if (_last == state) return;
        _last = state;
        _weather.FontSize = Size(CiBody); _source.FontSize = Size(11);
        _weather.Foreground = White(); _source.Foreground = White(.72);
        if (report is null)
        {
            _weather.Text = "天气未配置"; _source.IsVisible = false;
            ToolTip.SetTip(View, "请在组件设置中导入带时间戳的天气资料。"); return;
        }
        var temperature = report.Celsius is { } v && double.IsFinite(v) ? $"{v:0.#}°C" : null;
        _weather.Text = string.Join("  ", new[] { report.Place, report.Condition, temperature, stale ? null : report.Alerts }.Where(s => !string.IsNullOrWhiteSpace(s)));
        if (string.IsNullOrEmpty(_weather.Text)) _weather.Text = "气象记录";
        _source.IsVisible = true;
        _source.Text = $"{(stale ? "历史观测" : "观测")} {report.ObservedAt.ToLocalTime():MM/dd HH:mm}";
        ToolTip.SetTip(View, string.Join("\n", new[] { _source.Text, report.Alerts is { } alert ? $"观测时预警：{alert}" : null }.OfType<string>()));
    }
}
