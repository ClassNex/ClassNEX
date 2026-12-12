using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Threading;
using ClassNex.Services;

namespace ClassNex.Views;

public partial class MainWindow
{
    internal StackPanel BuildQuickAppearance(Action close)
    {
        var panel = new StackPanel { Spacing = 8, Margin = new Avalonia.Thickness(8, 4, 8, 12) };
        QuickSlider(panel, "主界面缩放", .5, 4, .05, () => AppServices.Settings.MainWindowScale,
            v => { AppServices.Settings.MainWindowScale = v; AppServices.SaveSettings(); }, v =>
            {
                if (RootScale.LayoutTransform is ScaleTransform scale)
                    scale.ScaleX = scale.ScaleY = Math.Clamp(v * AppServices.Settings.FontScale, .4, 5);
            });
        QuickSlider(panel, "背景不透明度", 0, 1, .01, () => AppServices.Settings.BackgroundOpacity,
            v => { AppServices.Settings.BackgroundOpacity = v; AppServices.SaveSettings(); }, v => { if (!AppServices.Settings.SplitOverlay) IslandBackground.Opacity = v; });
        var settings = AppServices.Settings;
        void Toggle(string title, bool current, Action<bool> change)
        {
            panel.Children.Add(new TextBlock { Text = title });
            var toggle = new ToggleSwitch { IsChecked = current, OnContent = "开", OffContent = "关" };
            toggle.IsCheckedChanged += (_, _) => { change(toggle.IsChecked == true); AppServices.SaveSettings(); };
            panel.Children.Add(toggle);
        }
        Toggle("自定义背景颜色", settings.UseOverlayBackground, v => settings.UseOverlayBackground = v);
        var color = new TextBox { Text = settings.OverlayBackgroundColor, Watermark = "背景色 #RRGGBB，留空跟随主题" };
        void SaveColor()
        {
            var value = color.Text?.Trim();
            if (!string.IsNullOrEmpty(value) && !Color.TryParse(value, out _)) { color.Text = settings.OverlayBackgroundColor; return; }
            settings.OverlayBackgroundColor = string.IsNullOrEmpty(value) ? null : value; AppServices.SaveSettings();
        }
        color.LostFocus += (_, _) => SaveColor();
        color.KeyDown += (_, e) => { if (e.Key == Key.Enter) SaveColor(); };
        panel.Children.Add(color);
        QuickSlider(panel, "圆角半径", 0, 64, 1, () => settings.OverlayCornerRadius ?? ClassroomCornerRadius,
            v => { settings.OverlayCornerRadius = v; AppServices.SaveSettings(); });
        QuickSlider(panel, "行间隔", 0, 80, 1, () => settings.OverlayRowSpacing, v => { settings.OverlayRowSpacing = v; AppServices.SaveSettings(); });
        Toggle("分体主界面", settings.SplitOverlay, v => settings.SplitOverlay = v);
        var more = new Button { Content = "更多外观设置", HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Stretch };
        var grip = new Border { Name = "MoveIslandHandle", Background = Avalonia.Media.Brushes.Transparent,
            MinHeight = 36, Cursor = new Cursor(StandardCursorType.SizeAll), Focusable = true,
            Child = WidgetCanvasWindow.IconText("\uE502", "拖动调整桌面主界面位置") };
        Avalonia.Automation.AutomationProperties.SetName(grip, "拖动主界面");
        grip.PointerPressed += IslandPressed; grip.PointerMoved += IslandMoved; grip.PointerReleased += IslandReleased;
        grip.PointerCaptureLost += (_, e) => { if (e.Pointer == _placementPointer) FinishIslandDrag(false); };
        panel.Children.Insert(0, grip);
        more.Click += (_, _) => { close(); App.OpenSettings("appearance"); };
        panel.Children.Add(more);
        return panel;
    }

    private static void QuickSlider(StackPanel panel, string name, double min, double max, double step,
        Func<double> read, Action<double> commit, Action<double>? preview = null)
    {
        var label = new TextBlock();
        var slider = new Slider { Minimum = min, Maximum = max, TickFrequency = step, SmallChange = step, IsSnapToTickEnabled = true, Value = read() };
        Avalonia.Automation.AutomationProperties.SetName(slider, name);
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(180) };
        var pending = false;
        void Save()
        {
            timer.Stop();
            if (!pending) return;
            pending = false;
            if (Math.Abs(read() - slider.Value) > .001) commit(slider.Value);
        }
        void Label() => label.Text = step >= 1 ? $"{name} · {slider.Value:0} px" : $"{name} · {slider.Value:P0}";
        Label();
        timer.Tick += (_, _) => Save();
        slider.ValueChanged += (_, _) => { Label(); preview?.Invoke(slider.Value); pending = true; timer.Stop(); timer.Start(); };
        slider.AddHandler(PointerReleasedEvent, (_, _) => Save(), RoutingStrategies.Bubble, true);
        slider.KeyUp += (_, _) => Save(); slider.LostFocus += (_, _) => Save(); panel.DetachedFromVisualTree += (_, _) => Save();
        panel.Children.Add(label); panel.Children.Add(slider);
    }
}
