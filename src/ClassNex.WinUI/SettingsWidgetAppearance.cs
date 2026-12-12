using ClassNex.Models;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace ClassNex.WinUI;

public sealed partial class NativeSettingsWindow
{
    private void WidgetAppearance(Func<AppSettings, WidgetConfig> widget)
    {
        var empty = new WidgetPresentation();
        WidgetPresentation Read(AppSettings settings) => widget(settings).Presentation ?? empty;
        void Set(AppSettings settings, WidgetPresentation style) => widget(settings).Presentation = style == empty ? null : style;
        var settings = _bridge.ReadSettings();
        var instance = widget(settings);
        WidgetGroup("WidgetHideRule", "按规则隐藏", "在指定时段隐藏此组件，其他时间仍按原来的显示设置展示。", "\uEFBF",
            () => Read(settings) is { HideRuleEnabled: true, HideWhen: not WidgetDisplayWhen.Always },
            v => Set(settings, Read(settings) with { HideRuleEnabled = v, HideWhen = Read(settings).HideWhen == WidgetDisplayWhen.Always ? WidgetDisplayWhen.Lesson : Read(settings).HideWhen }), () =>
            Choice("WidgetHideWhen", "隐藏条件", ["上课时", "课间时", "活动时", "当天无课时"], s => (int)Read(s).HideWhen - 1,
                (s, v) => Set(s, Read(s) with { HideWhen = (WidgetDisplayWhen)(v + 1), HideRuleEnabled = true })));
        void Length(string id, string title, Func<WidgetPresentation, double?> get, Func<WidgetPresentation, double?, WidgetPresentation> set,
            double initial, double maximum = 4096, string detail = "")
        {
            var field = Target(id, title, new NumberBox { Minimum = 0, Maximum = maximum, Width = 112, PlaceholderText = "自动",
                SpinButtonPlacementMode = NumberBoxSpinButtonPlacementMode.Compact });
            var enable = Target(id + "Enabled", title, new ToggleSwitch());
            var editor = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12 };
            editor.Children.Add(field); editor.Children.Add(TrailingSwitch(enable, id + "Enabled"));
            var last = initial;
            _bindings.Add(s =>
            {
                var next = get(Read(s));
                if (next.HasValue) last = next.Value;
                enable.IsOn = next.HasValue;
                field.Visibility = enable.IsOn ? Visibility.Visible : Visibility.Collapsed;
                if (!field.Value.Equals(next ?? double.NaN)) field.Value = next ?? double.NaN;
            });
            enable.Toggled += (_, _) =>
            {
                if (!_refreshing) Edit(s => Set(s, set(Read(s), enable.IsOn ? last : null)));
            };
            field.ValueChanged += (_, e) =>
            {
                double? next = double.IsFinite(e.NewValue) ? e.NewValue : null;
                if (!_refreshing && get(Read(_bridge.ReadSettings())) != next) Edit(s => Set(s, set(Read(s), next)));
            };
            Row(title, detail, editor);
        }
        void OptionalScale(string id, string title, string detail, Func<WidgetPresentation, double?> get,
            Func<WidgetPresentation, double?, WidgetPresentation> set, double maximum, double step, double initial)
        {
            var enable = Target(id + "Enabled", title, new ToggleSwitch());
            var slider = Target(id, title, new Slider { Width = 180, Maximum = maximum, StepFrequency = step });
            var editor = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10 };
            editor.Children.Add(slider); editor.Children.Add(TrailingSwitch(enable, id + "Enabled"));
            var last = initial;
            _bindings.Add(s =>
            {
                if (_pendingSlider?.Owner == slider) return;
                var value = get(Read(s));
                if (value.HasValue) last = value.Value;
                enable.IsOn = value.HasValue;
                slider.Visibility = enable.IsOn ? Visibility.Visible : Visibility.Collapsed;
                slider.Maximum = Math.Max(maximum, last); slider.Value = last;
            });
            enable.Toggled += (_, _) =>
            {
                if (_refreshing) return;
                var on = enable.IsOn;
                FlushSlider();
                Edit(s => Set(s, set(Read(s), on ? last : null)));
            };
            slider.ValueChanged += (_, e) =>
            {
                if (_refreshing || !enable.IsOn) return;
                var value = Math.Round(e.NewValue, 4);
                ScheduleSlider(slider, s => Set(s, set(Read(s), value)));
            };
            Row(title, detail, editor);
        }
        WidgetSection("外观", "\uEC4A");
        Scale("WidgetOpacity", "不透明度", 0, 1, .01, s => Read(s).Opacity, (s, v) => Set(s, Read(s) with { Opacity = v }), v => $"{v:P0}", "组件整体的不透明度。");
        void ApplyColor(AppSettings s, string? value, bool enabled)
        {
            var style = Read(s);
            Set(s, style with { Background = value, BackgroundEnabled = enabled,
                BackgroundOpacityEnabled = style.BackgroundOpacityEnabled ?? style.BackgroundEnabled });
        }
        var color = ColorButton("WidgetBackground", "背景颜色", s => Read(s).Background, (s, v) => ApplyColor(s, v, v != null), true);
        var toggle = Target("WidgetUseBackground", "自定义背景颜色", new ToggleSwitch());
        var group = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
        group.Children.Add(color); group.Children.Add(TrailingSwitch(toggle, "WidgetUseBackground"));
        _bindings.Add(s => { toggle.IsOn = Read(s) is { BackgroundEnabled: true, Background: not null }; color.Visibility = toggle.IsOn ? Visibility.Visible : Visibility.Collapsed; });
        toggle.Toggled += (_, _) =>
        {
            if (_refreshing) return;
            var accent = new Windows.UI.ViewManagement.UISettings().GetColorValue(Windows.UI.ViewManagement.UIColorType.Accent);
            Edit(s => ApplyColor(s, Read(s).Background ?? s.OverlayBackgroundColor ?? accent.ToString(), toggle.IsOn));
        };
        Row("自定义背景颜色", "启用后将覆盖当前组件的背景颜色。", group);
        OptionalScale("WidgetBackgroundOpacity", "自定义背景不透明度", "当前组件背景的不透明度，关闭时使用上级默认值。", p => p.EffectiveBackgroundOpacity,
            (p, v) => p with { BackgroundOpacity = v ?? p.BackgroundOpacity, BackgroundOpacityEnabled = v.HasValue }, 1, .05, Read(settings).BackgroundOpacity ?? 1);
        OptionalScale("WidgetRadius", "自定义背景圆角半径", "当前组件背景的圆角半径，调至最大时左右边缘为半圆。", p => p.CornerRadius,
            (p, v) => p with { CornerRadius = v }, 20, .5, 8);
        if (instance.Type != "divider")
        {
            WidgetSection("字体", "\uF26F");
            ClassroomFont? font = null;
            WidgetGroup("WidgetFont", "字体大小", "调整组件上各类字体的大小，覆盖全局字体设置。", "\uF273", () => Read(settings).Font != null,
                on => { if (!on) font = Read(settings).Font; Set(settings, Read(settings) with { Font = on ? font ?? settings.OverlayFont ?? new(Large: 20) : null }); },
                () => FontRows("WidgetFont", s => Read(s).Font, (s, v) => Set(s, Read(s) with { Font = v })));
            WidgetInk(instance, "WidgetUseInk", "WidgetInk");
        }
        WidgetSection("布局", "\uE929");
        var alignment = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 2 };
        foreach (var (value, label, glyph) in new[] { ("stretch", "拉伸", "\uE03E"), ("left", "左对齐", "\uE03A"), ("center", "居中", "\uE034"), ("right", "右对齐", "\uE03C") })
        {
            var button = WidgetIconButton("WidgetAlign_" + value, label, glyph,
                () => Edit(s => Set(s, Read(s) with { Alignment = Read(s).Alignment == value ? null : value })));
            button.Width = 44; button.Height = 36;
            button.Content = WidgetIcon(glyph, 14);
            var marker = WidgetSelectionMark();
            var cell = new Grid { CornerRadius = new CornerRadius(4) }; cell.Children.Add(button); cell.Children.Add(marker);
            _bindings.Add(s =>
            {
                var active = (Read(s).Alignment ?? "stretch") == value;
                marker.Visibility = active ? Visibility.Visible : Visibility.Collapsed;
                cell.Background = active ? WidgetBrush("SubtleFillColorSecondaryBrush") : _clearSurface;
            });
            alignment.Children.Add(cell);
        }
        Row("对齐方式", "指定组件在显示容器中对齐的方式。", alignment);
        Length("WidgetWidth", "固定宽度", p => p.Width, (p, v) => p with { Width = v }, 160, detail: "启用后，将使用固定宽度，下面的宽度限制无效。");
        ReminderDetail("WidgetAppearance", "宽度限制", "\uE7A9", _ => "限制组件的最大和最小宽度。", () =>
        {
            Length("WidgetMinWidth", "最小宽度", p => p.MinWidth, (p, v) => p with { MinWidth = v, MaxWidth = v > p.MaxWidth ? v : p.MaxWidth }, 40);
            Length("WidgetMaxWidth", "最大宽度", p => p.MaxWidth, (p, v) => p with { MaxWidth = v, MinWidth = v < p.MinWidth ? v : p.MinWidth }, 480);
        });
        double[]? margin = null;
        WidgetGroup("WidgetMarginEnabled", "自定义边距", "调整组件四周的留白。", "\uE0E1", () => Read(settings).Margin != null,
            on => { if (!on) margin = Read(settings).Margin; Set(settings, Read(settings) with { Margin = on ? margin ?? new double[4] : null }); }, () =>
        {
            var margins = new Grid { ColumnSpacing = 8, RowSpacing = 4 };
            for (var i = 0; i < 2; i++) { margins.ColumnDefinitions.Add(new()); margins.RowDefinitions.Add(new() { Height = GridLength.Auto }); }
            var sides = new[] { ("Left", "左"), ("Top", "上"), ("Right", "右"), ("Bottom", "下") };
            for (var i = 0; i < sides.Length; i++)
            {
                var index = i; var (key, name) = sides[i];
                var field = Target("WidgetMargin" + key, name + "边距", new NumberBox { Header = name + "边距", PlaceholderText = "默认", MinWidth = 0,
                    Minimum = -160, Maximum = 512, SpinButtonPlacementMode = NumberBoxSpinButtonPlacementMode.Compact });
                _bindings.Add(s => { var values = Read(s).Margin; var v = values is { Length: 4 } ? values[index] : double.NaN; if (!field.Value.Equals(v)) field.Value = v; });
                field.ValueChanged += (_, args) =>
                {
                    if (_refreshing) return;
                    var v = double.IsFinite(args.NewValue) ? args.NewValue : 0;
                    Edit(s => { var p = Read(s); var values = p.Margin is { Length: 4 } m ? m.ToArray() : new double[4]; values[index] = v;
                        Set(s, p with { Margin = values }); });
                };
                Grid.SetColumn(field, i % 2); Grid.SetRow(field, i / 2); margins.Children.Add(field);
            }
            _body.Children.Add(margins);
        });
        var reset = ActionButton("WidgetAppearanceReset", "恢复默认", () => { CommitInputs(); Edit(s => widget(s).Presentation = null); });
        _bindings.Add(s => reset.IsEnabled = widget(s).Presentation is not null);
        Row("恢复此组件的布局与外观", "保留内容、字号和排列顺序。", reset);
    }

    private void WidgetSection(string title, string glyph)
    {
        var header = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
        header.Children.Add(WidgetIcon(glyph, 14)); header.Children.Add(Text(title));
        _body.Children.Add(new Border { BorderBrush = WidgetBrush("DividerStrokeColorDefaultBrush"), BorderThickness = new Thickness(0, 1, 0, 0),
            Margin = new Thickness(0, 14, 0, 4), Padding = new Thickness(0, 9, 0, 0), Child = header });
    }
}
