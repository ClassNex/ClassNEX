using ClassNex.Models;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace ClassNex.WinUI;

public sealed partial class NativeSettingsWindow
{
    private void AddWidgetRuleShortcut(StackPanel tools, WidgetConfig item)
    {
        var rule = WidgetIconButton("WidgetRuleOptions", "编辑隐藏条件", "\uF30E");
        rule.Content = new FontIcon { Glyph = "\uE8EC", FontSize = 14 };
        var when = new ComboBox { Header = "隐藏条件", ItemsSource = new[] { "上课时", "课间时", "活动时", "当天无课时" } };
        rule.Flyout = new Flyout { Content = when };
        var toggle = Target("WidgetRuleToggle", "按规则隐藏", new ToggleSwitch { MinWidth = 0, OnContent = "按规则隐藏", OffContent = "按规则隐藏" });
        _bindings.Add(_ =>
        {
            var p = item.Presentation;
            toggle.IsOn = p is { HideRuleEnabled: true, HideWhen: not WidgetDisplayWhen.Always };
            when.SelectedIndex = Math.Clamp((int)(p?.HideWhen ?? WidgetDisplayWhen.Always) - 1, 0, 3);
        });
        when.SelectionChanged += (_, _) =>
        {
            if (!_refreshing && when.SelectedIndex >= 0 && rule.IsLoaded)
                Edit(_ => item.Presentation = (item.Presentation ?? new()) with { HideWhen = (WidgetDisplayWhen)(when.SelectedIndex + 1), HideRuleEnabled = true });
        };
        toggle.Toggled += (_, _) =>
        {
            if (_refreshing || !toggle.IsLoaded) return;
            Edit(_ => item.Presentation = (item.Presentation ?? new()) with
            { HideRuleEnabled = toggle.IsOn, HideWhen = (WidgetDisplayWhen)(Math.Max(0, when.SelectedIndex) + 1) });
        };
        tools.Children.Add(rule); tools.Children.Add(toggle);
    }

    private void WidgetInk(WidgetConfig instance, string toggleId, string colorId)
    {
        var group = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
        var toggle = Target(toggleId, "自定义字体颜色", new ToggleSwitch());
        var button = ColorButton(colorId, "字体颜色", _ => instance.FontColor, (_, v) =>
        { instance.FontColor = v; instance.UseCustomFontColor = v != null; }, true);
        group.Children.Add(button); group.Children.Add(TrailingSwitch(toggle, toggleId));
        _bindings.Add(_ => { toggle.IsOn = instance.UseCustomFontColor; button.Visibility = toggle.IsOn ? Visibility.Visible : Visibility.Collapsed; });
        toggle.Toggled += (_, _) =>
        {
            if (!_refreshing) Edit(_ => { instance.UseCustomFontColor = toggle.IsOn; if (toggle.IsOn) instance.FontColor ??= "#FFFFFFFF"; });
        };
        if (toggleId == "WidgetUseInk") Row("字体颜色", "调整字体颜色，将覆盖全局字体颜色。", group);
        else Row("自定义字体颜色", "选择要显示文本的颜色。", group);
    }

    private void WidgetGroup(string id, string title, string detail, string icon, Func<bool> read, Action<bool> set, Action fill)
    {
        var body = new StackPanel { Spacing = 4 };
        var toggle = Target(id, title, new ToggleSwitch());
        var header = CardHeader(icon, title, SettingCaption(detail));
        ((FontIcon)header.Children[0]).FontFamily = _widgetIconFont;
        header.Margin = new Thickness(0, 10, 0, 10);
        header.ColumnDefinitions.Add(new() { Width = GridLength.Auto });
        var action = TrailingSwitch(toggle, id); Grid.SetColumn(action, 2); header.Children.Add(action);
        var expander = Target(id + "Options", title, Disclosure(header, body, SettingsCardHeight));
        expander.Padding = new Thickness(56, 6, 16, 6);
        expander.SizeChanged += (_, e) => expander.Padding = new Thickness(e.NewSize.Width < 580 ? 16 : 56, 6, 16, 6);
        expander.IsExpanded = read();
        _bindings.Add(_ => toggle.IsOn = read());
        toggle.Toggled += (_, _) =>
        {
            if (_refreshing) return;
            expander.IsExpanded = toggle.IsOn; Edit(_ => set(toggle.IsOn));
        };
        var parent = _body; _body = body; _currentExpander = expander;
        try { fill(); } finally { _body = parent; _currentExpander = null; }
        parent.Children.Add(expander);
    }

    private void WidgetScheduleOptions(WidgetConfig w)
    {
        var profile = ActionButton("WidgetOpenProfile", "查看…", () => _bridge.Command(NativeSettingsKeys.Profile));
        _body.Children.Add(new InfoBar { IsOpen = true, IsClosable = true, Message = "课程与临时调课可在编辑档案中更改。", ActionButton = profile });
        WidgetGroup("WidgetTimeDetails", "显示时间点附加信息", "在当前的时间点上显示当前时间点的附加信息。", "\uF14B", () => w.ShowTimeDetails,
            v => { w.IsCountdownEnabled ??= w.ShowTimeDetails; w.ShowTimeDetails = v; }, () =>
        {
            Choice("WidgetExtraInfo", "要显示的附加信息", ["时间点持续时间", "已过时间/持续时间", "剩余时间/持续时间", "已过时间百分比", "剩余时间", "倒计时"], _ => w.ExtraInfoType, (_, v) => w.ExtraInfoType = v);
            Number("WidgetExactSeconds", "显示精确倒计时", 0, 86400, _ => w.ExtraInfo4ShowSecondsSeconds, (_, v) => w.ExtraInfo4ShowSecondsSeconds = v);
        });
        WidgetGroup("WidgetCountdown", "时间点结束倒计时", "在当前时间点将要结束时显示倒计时。", "\uF361", () => (w.IsCountdownEnabled ?? w.ShowTimeDetails) && w.CountdownSeconds > 0,
            v => { w.IsCountdownEnabled = v; if (v && w.CountdownSeconds <= 0) w.CountdownSeconds = 60; }, () =>
        {
            Number("WidgetCountdownSeconds", "时间点结束倒计时时长（秒）", 0, 86400, _ => w.CountdownSeconds, (_, v) => w.CountdownSeconds = v);
            Switch("WidgetApproximate", "使用模糊倒计时", _ => w.IsNonExactCountdownEnabled, (_, v) => w.IsNonExactCountdownEnabled = v);
        });
        Switch("WidgetCurrentOnly", "上课时仅显示当前课程", _ => w.ShowCurrentLessonOnlyOnClass, (_, v) => w.ShowCurrentLessonOnlyOnClass = v, "处于上课类型的时间点时，只显示当前时间点。");
        Switch("WidgetHideFinished", "不显示已结束的课程", _ => w.HideFinishedClass, (_, v) => w.HideFinishedClass = v, "隐藏已结束的课程，只显示当前课程与暂未开始的课程。");
        Switch("WidgetFade", "淡化上过的课程", _ => w.FadeCompletedClasses, (_, v) => w.FadeCompletedClasses = v, "已经上过的课程将被淡化显示。");
        Switch("WidgetChanged", "标记换课课程", _ => w.HighlightChangedClass, (_, v) => w.HighlightChangedClass = v, "用高亮色标记临时课表中调换的科目。");
        Scale("WidgetSpacing", "课程表文本间距", .5, 2, .05, _ => w.ScheduleSpacing, (_, v) => w.ScheduleSpacing = v, v => $"{v:0.00}×", "使课程表显示更紧凑或宽松。");
        WidgetGroup("WidgetPlaceholder", "无课程时显示占位符", "当天没有课程或课程全部结束且不显示明天课表时，显示指定的占位符。", "\uE51C", () => w.ShowPlaceholderOnEmptyClassPlan, v => w.ShowPlaceholderOnEmptyClassPlan = v, () =>
        {
            Field("WidgetEmpty", "当日没有课程的占位符内容", _ => w.PlaceholderTextNoClass, (_, v) => w.PlaceholderTextNoClass = v);
            Field("WidgetFinished", "当日课程结束的占位符内容", _ => w.PlaceholderTextAllClassEnded, (_, v) => w.PlaceholderTextAllClassEnded = v);
        });
        Choice("WidgetTomorrow", "显示明天课表", ["不显示", "放学后显示", "总是显示", "无展示课程时显示"], _ => w.TomorrowScheduleShowMode, (_, v) => w.TomorrowScheduleShowMode = v, "设置什么时候显示明天课表。");
    }
}
