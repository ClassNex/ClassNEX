using ClassNex.Services;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Markup;
using Microsoft.UI.Xaml.Media;
using Windows.ApplicationModel.DataTransfer;
using Windows.System;

namespace ClassNex.WinUI;

public sealed partial class NativeSettingsWindow
{
    private readonly FontFamily _widgetIconFont = new("ms-appx:///Assets/NotificationFonts/FluentSystemIcons-Resizable.ttf#FluentSystemIcons-Resizable");
    private Style? _widgetSplitterStyle;

    private FontIcon WidgetIcon(string glyph, double size) => new()
    {
        FontFamily = _widgetIconFont, Glyph = glyph, FontSize = size, IsTextScaleFactorEnabled = false,
        VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center
    };

    private Button WidgetIconButton(string id, string label, string glyph, Action? click = null)
    {
        var button = Target(id, label, new Button());
        if (click != null) button.Click += (_, _) => click();
        button.Style = ButtonStyle("SubtleButtonStyle");
        button.Content = WidgetIcon(glyph, 16);
        button.Width = 36; button.Height = 32; button.MinWidth = 0; button.Padding = new Thickness(0);
        ToolTipService.SetToolTip(button, label);
        return button;
    }

    private static MenuFlyoutItem WidgetMenuItem(string id, string label, Action action)
    {
        var item = new MenuFlyoutItem { Text = label };
        Identify(item, id, label);
        item.Click += (_, _) => action();
        return item;
    }

    private MenuFlyout WidgetLayoutMenu()
    {
        var menu = new MenuFlyout();
        menu.Items.Add(WidgetMenuItem("WidgetOrderMode", _widgetListView ? "按行排列" : "顺序列表", () =>
        {
            CommitInputs(); _widgetListView = !_widgetListView; RenderPage();
        }));
        menu.Items.Add(WidgetMenuItem("EditDesktop", "在桌面上编辑…", () => { CommitInputs(); _bridge.Command(NativeSettingsKeys.EditOverlay); }));
        menu.Items.Add(new MenuFlyoutSeparator());
        menu.Items.Add(WidgetMenuItem("WidgetsReset", "恢复默认布局…", ConfirmWidgetReset));
        return menu;
    }

    private void AddWidgetSplitter(ScrollViewer preview)
    {
        _widgetSplitterStyle ??= (Style)XamlReader.Load("""
            <Style xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" TargetType="Thumb">
                <Setter Property="Template"><Setter.Value><ControlTemplate TargetType="Thumb">
                    <Grid Background="Transparent"><Border VerticalAlignment="Center" Height="2" Background="{ThemeResource DividerStrokeColorDefaultBrush}"/></Grid>
                </ControlTemplate></Setter.Value></Setter>
            </Style>
            """);
        var grip = Target("WidgetSplitter", "调整布局预览高度", new Thumb
        {
            Height = 8, Style = _widgetSplitterStyle, IsTabStop = true, UseSystemFocusVisuals = true,
            HorizontalAlignment = HorizontalAlignment.Stretch, Margin = new Thickness(-12, -3, -12, -3)
        });
        AutomationProperties.SetHelpText(grip, "拖动或使用上下方向键调整预览高度。");
        void SetHeight(double height) => preview.Height = _widgetStripHeight = Math.Clamp(height, 43.2, 250);
        grip.DragDelta += (_, args) => SetHeight(preview.Height + args.VerticalChange);
        grip.KeyDown += (_, args) =>
        {
            switch (args.Key)
            {
                case VirtualKey.Up: SetHeight(preview.Height - 8); break;
                case VirtualKey.Down: SetHeight(preview.Height + 8); break;
                case VirtualKey.Home: SetHeight(43.2); break;
                case VirtualKey.End: SetHeight(250); break;
                default: return;
            }
            args.Handled = true;
        };
        _body.Children.Add(grip);
    }

    private void AddWidgetCatalog(Action<string> add)
    {
        var grid = Target("WidgetCatalog", "组件库", new Grid { HorizontalAlignment = HorizontalAlignment.Stretch });
        foreach (var entry in WidgetRegistry.CatalogTypes)
        {
            var button = ActionButton("WidgetAdd_" + entry.Type, "添加" + entry.DisplayName, () => add(entry.Type));
            button.Style = ButtonStyle("SubtleButtonStyle");
            button.HorizontalAlignment = button.HorizontalContentAlignment = HorizontalAlignment.Stretch;
            button.VerticalContentAlignment = VerticalAlignment.Center;
            button.Padding = new Thickness(0, 0, 8, 0); button.Height = 70; button.MinWidth = 0; button.CanDrag = true;
            button.DragStarting += (_, args) => { args.AllowedOperations = DataPackageOperation.Copy; args.Data.SetData(WidgetTypeFormat, entry.Type); };
            ToolTipService.SetToolTip(button, entry.Description);
            var layout = new Grid { Height = 50 };
            layout.ColumnDefinitions.Add(new() { Width = new GridLength(24) });
            layout.ColumnDefinitions.Add(new() { Width = new GridLength(36) });
            layout.ColumnDefinitions.Add(new() { Width = new GridLength(1, GridUnitType.Star) });
            layout.RowDefinitions.Add(new() { Height = GridLength.Auto });
            layout.RowDefinitions.Add(new() { Height = new GridLength(1, GridUnitType.Star) });
            var thumb = WidgetIcon("\uEE44", 16); thumb.Opacity = 0;
            Grid.SetRowSpan(thumb, 2); layout.Children.Add(thumb);
            button.PointerEntered += (_, _) => thumb.Opacity = .65;
            button.PointerExited += (_, _) => thumb.Opacity = 0;
            var icon = WidgetIcon(entry.Glyph, 32); icon.Margin = new Thickness(0, -4, 4, 0);
            Grid.SetColumn(icon, 1); Grid.SetRowSpan(icon, 2); layout.Children.Add(icon);
            var title = new TextBlock { Text = entry.DisplayName, FontSize = 14, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 0, 0, 1) };
            Grid.SetColumn(title, 2); layout.Children.Add(title);
            var caption = new TextBlock { Text = entry.Description, Opacity = .75, FontSize = 12, TextWrapping = TextWrapping.Wrap,
                MaxLines = 2, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Top };
            Grid.SetColumn(caption, 2); Grid.SetRow(caption, 1); layout.Children.Add(caption);
            button.Content = layout; grid.Children.Add(button);
        }
        void Arrange(double width)
        {
            var columns = Math.Max(1, (int)Math.Round(width / 225));
            if (columns == grid.ColumnDefinitions.Count) return;
            grid.ColumnDefinitions.Clear(); grid.RowDefinitions.Clear();
            for (var i = 0; i < columns; i++) grid.ColumnDefinitions.Add(new() { Width = new GridLength(1, GridUnitType.Star) });
            for (var i = 0; i < grid.Children.Count; i++)
            {
                if (i % columns == 0) grid.RowDefinitions.Add(new() { Height = GridLength.Auto });
                var cell = (FrameworkElement)grid.Children[i]; Grid.SetColumn(cell, i % columns); Grid.SetRow(cell, i / columns);
            }
        }
        Arrange(_body.ActualWidth);
        grid.SizeChanged += (_, e) => Arrange(e.NewSize.Width);
        _body.Children.Add(grid);
    }
}
