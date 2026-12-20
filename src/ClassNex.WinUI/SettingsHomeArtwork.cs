using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using Windows.Foundation;
using Windows.UI;
using Windows.UI.ViewManagement;
using static ClassNex.WinUI.NativeSettingsKeys;

namespace ClassNex.WinUI;

public sealed partial class NativeSettingsWindow
{
    private sealed record HomeScene(string Name, uint Accent, uint Sky, uint Horizon, uint Ridge, uint Foreground, double Sun);
    private static readonly HomeScene[] Scenes =
    [
        new("跟随主题", 0,        0x226685, 0xA8E1DA, 0x2B868F, 0x103C56, .64),
        new("冰川蓝", 0x418AE5, 0x365491, 0xCCEBFF, 0x5282BE, 0x182E60, .79),
        new("落日橙", 0xDC753A, 0xA44F57, 0xFFD591, 0xBC6649, 0x512D3C, .33),
        new("鸢尾紫", 0x9874D9, 0x503F8A, 0xEDCAF5, 0x966BB6, 0x362962, .22),
        new("松林绿", 0x339970, 0x38756F, 0xE1EDB2, 0x539079, 0x0D4844, .74),
        new("湖水青", 0x21A4B7, 0x0F4C6D, 0x74E4E6, 0x19799B, 0x092642, .48)
    ];

    private static Color SceneColor(uint rgb, byte alpha = 255) => Color.FromArgb(alpha, (byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);

    private static LinearGradientBrush Wash(Color start, Color end, bool horizontal = false) => new()
    {
        EndPoint = horizontal ? new Point(1, 0) : new Point(0, 1),
        GradientStops = { new GradientStop { Color = start }, new GradientStop { Color = end, Offset = 1 } }
    };

    private static Grid Landscape(HomeScene scene, bool banner)
    {
        var width = banner ? 800 : 160;
        var backdrop = new Grid { IsHitTestVisible = false, Background = Wash(SceneColor(scene.Sky), SceneColor(scene.Horizon)) };
        var sky = new Canvas { Width = width, Height = 100 };
        var sun = new Ellipse { Width = banner ? 34 : 14, Height = banner ? 34 : 14, VerticalAlignment = VerticalAlignment.Top,
            HorizontalAlignment = HorizontalAlignment.Left, Fill = new SolidColorBrush(Microsoft.UI.Colors.White), Opacity = .84 };
        backdrop.SizeChanged += (_, args) => sun.Margin = new Thickness(args.NewSize.Width * (banner ? .50 : scene.Sun) - sun.Width / 2, args.NewSize.Height * .18, 0, 0);
        backdrop.Children.Add(sun);
        for (int i = 0; i < 4; i++)
        {
            var points = new PointCollection { new(0, 100) };
            var phase = scene.Sun * 18 + i * 3.8;
            for (int u = 0; u <= width; u += 4)
            {
                var t = u * .038 + phase;
                var y = 47 + i * 12 + Math.Sin(t) * 8 + Math.Cos(t * 2.3) * 4 + Math.Sin(t * 5.4) * 1.4 + Math.Sin(u * .8) * .7;
                points.Add(new Point(u, y));
            }
            points.Add(new Point(width, 100));
            sky.Children.Add(new Polygon { Points = points, Opacity = .38 + i * .2,
                Fill = Wash(SceneColor(i < 2 ? scene.Ridge : scene.Foreground), SceneColor(i < 2 ? scene.Horizon : scene.Foreground)) });
        }
        backdrop.Children.Add(new Viewbox { Child = sky, Stretch = Stretch.Fill });
        if (banner) backdrop.Children.Add(new Rectangle { Fill = Wash(SceneColor(scene.Foreground, 245), SceneColor(scene.Foreground, 8), true) });
        return backdrop;
    }

    private static HomeScene? ChosenScene(string? accent) => string.IsNullOrEmpty(accent) ? Scenes[0] :
        Scenes.Skip(1).FirstOrDefault(item => $"#{item.Accent:X6}".Equals(accent, StringComparison.OrdinalIgnoreCase));

    private Grid HomeBanner()
    {
        var banner = new Grid { CornerRadius = new CornerRadius(8), MinHeight = 186, Margin = new Thickness(0, 2, 0, 2) };
        var art = new Border { IsHitTestVisible = false };
        banner.Children.Add(art);
        var layout = new Grid { Margin = new Thickness(26, 22, 26, 22), RowSpacing = 16, ColumnSpacing = 16, VerticalAlignment = VerticalAlignment.Center };
        layout.ColumnDefinitions.Add(new()); layout.ColumnDefinitions.Add(new() { Width = GridLength.Auto });
        layout.RowDefinitions.Add(new() { Height = GridLength.Auto }); layout.RowDefinitions.Add(new() { Height = GridLength.Auto });
        banner.Children.Add(layout);
        var ink = new SolidColorBrush(Microsoft.UI.Colors.White);
        var brand = Text("ClassNEX"); brand.CharacterSpacing = 70; brand.Opacity = .88;
        var greeting = Target("HomeGreeting", "问候语", Text(""));
        greeting.FontSize = 30; greeting.MaxLines = 2; greeting.TextTrimming = TextTrimming.CharacterEllipsis;
        var date = Text(""); date.Opacity = .94;
        var labels = new StackPanel { Spacing = 6, VerticalAlignment = VerticalAlignment.Center, Children = { brand, greeting, date } };
        layout.Children.Add(labels);

        var time = Text(""); time.FontSize = 26;
        var subject = Text(""); subject.FontSize = 17;
        var detail = SettingCaption("");
        foreach (var text in new[] { subject, detail })
        {
            text.TextWrapping = TextWrapping.NoWrap; text.TextTrimming = TextTrimming.CharacterEllipsis;
        }
        var track = new ProgressBar { Maximum = 1, Height = 4, Margin = new Thickness(0, 4, 0, 0), IsHitTestVisible = false };
        var summary = new StackPanel { Spacing = 2, Children = { subject, detail, track }, VerticalAlignment = VerticalAlignment.Center };
        var panel = new Grid { ColumnSpacing = 15 };
        panel.ColumnDefinitions.Add(new() { Width = GridLength.Auto }); panel.ColumnDefinitions.Add(new());
        panel.Children.Add(time); Grid.SetColumn(summary, 1); panel.Children.Add(summary);
        var schedule = Target("HomeSchedule", "打开课表", new Button { Style = NavigationCardStyle, CornerRadius = new CornerRadius(12),
            HorizontalContentAlignment = HorizontalAlignment.Stretch, Padding = new Thickness(18, 13, 18, 13), Content = panel, MaxWidth = 328 });
        schedule.RequestedTheme = ElementTheme.Dark;
        schedule.Click += (_, _) => Navigate("profile", null);
        var courseTip = new ToolTip();
        ToolTipService.SetToolTip(schedule, courseTip);
        Grid.SetColumn(schedule, 1); layout.Children.Add(schedule);
        layout.SizeChanged += (_, args) =>
        {
            var width = args.NewSize.Width;
            var compact = width < 580;
            Grid.SetColumn(schedule, compact ? 0 : 1); Grid.SetRow(schedule, compact ? 1 : 0);
            schedule.HorizontalAlignment = compact ? HorizontalAlignment.Left : HorizontalAlignment.Right;
            schedule.Width = compact ? Math.Min(328, width) : Math.Clamp(width * .46, 270, 328);
            layout.ColumnSpacing = compact ? 0 : 16;
            layout.RowSpacing = compact ? 16 : 0;
        };
        HomeScene? active = null;
        _bindings.Add(s =>
        {
            var scene = ChosenScene(s.EffectiveAccent) ?? Scenes[0];
            if (scene != active)
            {
                active = scene;
                art.Child = Landscape(scene, true);
            }
            var contrast = HighContrast;
            art.Visibility = contrast ? Visibility.Collapsed : Visibility.Visible;
            if (contrast) schedule.ClearValue(Control.BackgroundProperty);
            else schedule.Background = new SolidColorBrush(SceneColor(scene.Foreground, 235));
            foreach (var text in new[] { brand, date, greeting })
                if (contrast) text.ClearValue(TextBlock.ForegroundProperty); else text.Foreground = ink;
            _refreshHomeCourse?.Invoke();
        });
        _refreshHomeCourse = () =>
        {
            var snapshot = _bridge.ReadOverlay();
            var now = snapshot.Now;
            if (_homeClock != null) _homeClock.Interval = TimeSpan.FromMilliseconds(60050 - now.Second * 1000 - now.Millisecond);
            var day = snapshot.Today;
            var salutation = now.Hour switch { < 5 => "夜深了", < 9 => "早上好", < 12 => "上午好", < 14 => "中午好", < 18 => "下午好", _ => "晚上好" };
            var account = _bridge.Status(AccountName).Trim();
            greeting.Text = account.Length == 0 ? salutation : $"{salutation}，{account}";
            date.Text = $"{now:M月d日}   {day.DayText}   {day.ParityText}";
            time.Text = now.ToString("HH:mm");
            var current = day.Current; var next = day.Next;
            subject.Text = !snapshot.HasTimetable ? "设置课表" : day.IsEmpty ? "今天没有课程" :
                current != null ? Or(current.Subject, current.DisplayName) : next != null ? "下一节 · " + Or(next.Subject, next.DisplayName) : "今日课程已结束";
            detail.Text = current != null ? next != null ? $"{current.EndText} 下课  ·  下节 {Or(next.Subject, next.DisplayName)}" : $"{current.EndText} 下课" :
                next != null ? next.TimeRange : !snapshot.HasTimetable ? "打开档案开始编排" : "查看课表";
            track.Visibility = current == null ? Visibility.Collapsed : Visibility.Visible;
            if (current != null) track.Value = Math.Clamp((now.TimeOfDay - current.Start).TotalSeconds / Math.Max(1, (current.End - current.Start).TotalSeconds), 0, 1);
            Identify(schedule, "HomeSchedule", $"{subject.Text}，{detail.Text}，打开课表");
            courseTip.Content = $"{subject.Text}\n{detail.Text}\n打开课表";
        };
        return banner;
    }

    private Grid HomeSwatches()
    {
        var gallery = new Grid { ColumnSpacing = 6, RowSpacing = 6, Margin = new Thickness(17, 0, 17, 17) };
        for (int i = 0; i < 3; i++) gallery.ColumnDefinitions.Add(new());
        for (int i = 0; i < 2; i++) gallery.RowDefinitions.Add(new() { Height = GridLength.Auto });
        for (int i = 0; i < Scenes.Length; i++)
        {
            var scene = Scenes[i];
            var accent = new SolidColorBrush(scene.Accent == 0 ? _motion.GetColorValue(UIColorType.Accent) : SceneColor(scene.Accent));
            var preview = new Grid { CornerRadius = new CornerRadius(5), Height = 84 };
            preview.Children.Add(Landscape(scene, false));
            var miniature = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 3, VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 0, 0, 9) };
            foreach (var width in new[] { 13, 28, 16 })
                miniature.Children.Add(new Border { Width = width, Height = 13, CornerRadius = new CornerRadius(3),
                    Background = new SolidColorBrush(Microsoft.UI.Colors.White) { Opacity = .89 },
                    Child = new Border { Background = accent, Height = 2, CornerRadius = new CornerRadius(1), Margin = new Thickness(3, 0, 3, 0) } });
            preview.Children.Add(miniature);
            preview.Children.Add(new Border { Background = accent, Width = 21, Height = 14, CornerRadius = new CornerRadius(3), Margin = new Thickness(6),
                VerticalAlignment = VerticalAlignment.Bottom, HorizontalAlignment = HorizontalAlignment.Right });
            var button = Target("HomeAccent" + i, scene.Name, new Button { Style = ButtonStyle("SubtleButtonStyle"), Content = preview,
                Padding = new Thickness(1), BorderThickness = new Thickness(2), CornerRadius = new CornerRadius(8),
                HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Stretch });
            ToolTipService.SetToolTip(button, scene.Name);
            button.Click += (_, _) => Edit(s => { s.AccentSource = null; s.ThemeAccentColor = scene.Accent == 0 ? null : $"#{scene.Accent:X6}"; });
            _bindings.Add(s =>
            {
                var selected = ChosenScene(s.EffectiveAccent) == scene;
                button.BorderBrush = selected ? WidgetBrush("AccentFillColorDefaultBrush") : _clearSurface;
                Microsoft.UI.Xaml.Automation.AutomationProperties.SetItemStatus(button, selected ? "已选择" : "");
            });
            Grid.SetColumn(button, i % 3); Grid.SetRow(button, i / 3); gallery.Children.Add(button);
        }
        return gallery;
    }
}
