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
            CommitInputs(); _widgetListView = !_widgetListView;
            if (_widgetListView) { _widgetContainer = null; _contentTrail.Clear(); }
            RenderPage();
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
                    <Grid Background="Transparent"><Border VerticalAlignment="Center" Height="6" Background="{ThemeResource DividerStrokeColorDefaultBrush}"/></Grid>
                </ControlTemplate></Setter.Value></Setter>
            </Style>
            """);
        var grip = Target("WidgetSplitter", "调整布局预览高度", new Thumb
        {
            Height = 8, Style = _widgetSplitterStyle, IsTabStop = true, UseSystemFocusVisuals = true,
            HorizontalAlignment = HorizontalAlignment.Stretch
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

    private void AddWidgetCatalog(Button filters)
    {
        var bar = new Grid { ColumnSpacing = 6 };
        bar.ColumnDefinitions.Add(new()); bar.ColumnDefinitions.Add(new() { Width = GridLength.Auto });
        var search = Target("WidgetSearch", "搜索组件", new TextBox { PlaceholderText = "搜索组件", MinWidth = 0 });
        var category = Target("WidgetCategory", "分类", new ComboBox { ItemsSource = new[] { "全部", "内容", "容器" }, SelectedIndex = 0, MinWidth = 84 });
        Grid.SetColumn(category, 1); bar.Children.Add(search); bar.Children.Add(category);
        bar.Width = 260; filters.Flyout = new Flyout { Content = bar };
        var tip = SettingCaption("没有符合条件的组件。");
        _body.Children.Add(tip);
        var grid = Target("WidgetCatalog", "组件库", new Grid { HorizontalAlignment = HorizontalAlignment.Stretch });
        var marks = new Dictionary<Button, Border>();
        void Highlight(Button button, bool selected)
        {
            marks[button].Visibility = selected ? Visibility.Visible : Visibility.Collapsed;
            button.Background = selected ? WidgetBrush("SubtleFillColorSecondaryBrush") : _clearSurface;
        }
        foreach (var entry in WidgetRegistry.CatalogTypes)
        {
            var button = Target("WidgetAdd_" + entry.Type, "拖动添加" + entry.DisplayName, new Button { Tag = entry });
            button.Style = ButtonStyle("SubtleButtonStyle");
            button.HorizontalAlignment = button.HorizontalContentAlignment = HorizontalAlignment.Stretch;
            button.VerticalContentAlignment = VerticalAlignment.Center;
            button.Padding = new Thickness(0, 0, 8, 0); button.Height = 66; button.Margin = new Thickness(2); button.MinWidth = 0; button.CanDrag = true;
            void Select()
            {
                _catalogSelection = entry.Type;
                foreach (var cell in marks.Keys) Highlight(cell, cell == button);
            }
            button.Click += (_, _) => Select();
            button.DragStarting += (_, args) => { Select(); args.AllowedOperations = DataPackageOperation.Copy; args.Data.SetData(WidgetTypeFormat, entry.Type); };
            ToolTipService.SetToolTip(button, entry.Description);
            var layout = new Grid { Height = 52 };
            layout.ColumnDefinitions.Add(new() { Width = new GridLength(16) });
            layout.ColumnDefinitions.Add(new() { Width = new GridLength(36) });
            layout.ColumnDefinitions.Add(new() { Width = new GridLength(1, GridUnitType.Star) });
            layout.RowDefinitions.Add(new() { Height = GridLength.Auto });
            layout.RowDefinitions.Add(new() { Height = new GridLength(1, GridUnitType.Star) });
            var mark = marks[button] = WidgetSelectionMark();
            Grid.SetRowSpan(mark, 2); layout.Children.Add(mark); Highlight(button, _catalogSelection == entry.Type);
            var icon = WidgetIcon(entry.Glyph, 32); icon.Margin = new Thickness(0, -4, 4, 0);
            Grid.SetColumn(icon, 1); Grid.SetRowSpan(icon, 2); layout.Children.Add(icon);
            var title = new TextBlock { Text = entry.DisplayName, FontSize = 14, LineHeight = 18, LineStackingStrategy = LineStackingStrategy.BlockLineHeight,
                TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 0, 0, 1) };
            Grid.SetColumn(title, 2); layout.Children.Add(title);
            var caption = new TextBlock { Text = entry.Description, Opacity = .75, FontSize = 12, TextWrapping = TextWrapping.Wrap,
                LineHeight = 15, LineStackingStrategy = LineStackingStrategy.BlockLineHeight, MaxLines = 2,
                TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Top };
            Grid.SetColumn(caption, 2); Grid.SetRow(caption, 1); layout.Children.Add(caption);
            button.Content = layout; grid.Children.Add(button);
        }
        void Arrange(double width, bool filter = false)
        {
            var columns = Math.Max(1, (int)Math.Round(width / 225));
            if (columns == grid.ColumnDefinitions.Count && !filter) return;
            var matches = WidgetRegistry.Filter(search.Text, category.SelectedIndex).ToHashSet();
            grid.ColumnDefinitions.Clear(); grid.RowDefinitions.Clear();
            for (var i = 0; i < columns; i++) grid.ColumnDefinitions.Add(new() { Width = new GridLength(1, GridUnitType.Star) });
            var position = 0;
            foreach (var cell in grid.Children.OfType<Button>())
            {
                var show = matches.Contains((WidgetTypeInfo)cell.Tag);
                cell.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
                if (!show) continue;
                if (position % columns == 0) grid.RowDefinitions.Add(new() { Height = GridLength.Auto });
                Grid.SetColumn(cell, position % columns); Grid.SetRow(cell, position / columns); position++;
            }
            tip.Visibility = position == 0 ? Visibility.Visible : Visibility.Collapsed;
        }
        search.TextChanged += (_, _) => Arrange(grid.ActualWidth, true);
        category.SelectionChanged += (_, _) => Arrange(grid.ActualWidth, true);
        Arrange(_body.ActualWidth);
        grid.SizeChanged += (_, e) => Arrange(e.NewSize.Width);
        _body.Children.Add(grid);
    }
}
