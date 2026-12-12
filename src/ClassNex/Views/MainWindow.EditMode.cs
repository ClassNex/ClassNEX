using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using ClassNex.Models;
using ClassNex.Services;
using ClassNex.Styles;

namespace ClassNex.Views;

public partial class MainWindow
{
    private WidgetCanvasWindow? _editor;
    private bool _editMode => _editor != null;
    internal WidgetCanvasWindow? Editor => _editor;

    public bool IsEditMode => _editMode;

    private volatile bool _canPresentReminder;
    internal bool CanPresentReminder => _canPresentReminder;
    internal double ReminderScale => Math.Max(0.1, AppServices.Settings.EffectiveScale);
    private void UpdateReminderAvailability() => _canPresentReminder = !_closed && IsVisible && !_editMode && !_nexPanelActive;

    public void EnterEditMode()
    {
        if (_closed) return;
        if (_editor is { } existing) { if (existing.WindowState == WindowState.Minimized) existing.WindowState = WindowState.Maximized; existing.Activate(); return; }
        if (_nexPanelActive) HideNexPanel();
        var editor = new WidgetCanvasWindow(this);
        _editor = editor;
        editor.Closed += (_, _) =>
        {
            if (!ReferenceEquals(_editor, editor)) return;
            FinishIslandDrag(false);
            _editor = null;
            UpdateReminderAvailability();
            if (!_closed) ApplySettings();
        };
        UpdateReminderAvailability();
        if (_showingNotification) HideNotificationMask();
        ApplySettings();
        if (PlacementScreen() is { } screen) editor.Position = screen.WorkingArea.Position;
        editor.Show();
    }

    public void ExitEditMode()
    {
        _editor?.Close();
    }

    private void OnMenuEnterEditMode(object? sender, RoutedEventArgs e) => EnterEditMode();

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (_editMode && e.Key == Key.Escape && !e.Handled)
        {
            ExitEditMode(); e.Handled = true;
            return;
        }
        base.OnKeyDown(e);
    }

    internal static MenuFlyout BuildMoreFlyout(WidgetConfig config, Action<WidgetConfig>? select = null)
    {
        var flyout = new MenuFlyout();

        var path = WidgetConfig.PathTo(AppServices.Settings.Widgets, config);
        var sorted = path.Length > 1 ? path[^2].Children! : WidgetConfig.InDisplayOrder(AppServices.Settings.Widgets).ToList();
        var index = sorted.IndexOf(config);
        var up = new MenuItem { Header = "向前移动", IsEnabled = index > 0 };
        up.Click += (_, _) => AppServices.Widgets.Move(config, -1);
        var down = new MenuItem { Header = "向后移动", IsEnabled = index + 1 < sorted.Count };
        down.Click += (_, _) => AppServices.Widgets.Move(config, 1);
        var rows = sorted.Select(w => w.Row).Distinct().ToArray();
        var currentRow = Array.IndexOf(rows, config.Row);
        MenuItem RowAction(string name, int? row, bool enabled)
        {
            var item = new MenuItem { Header = name, IsEnabled = enabled };
            item.Click += (_, _) => { if (WidgetConfig.MoveToRowEnd(AppServices.Settings.Widgets, config, row) >= 0) AppServices.Widgets.Save(); };
            return item;
        }
        var copy = new MenuItem { Header = "创建副本" };
        copy.Click += (_, _) => { if (AppServices.Widgets.Duplicate(config) is { } duplicate) select?.Invoke(duplicate); };
        var remove = new MenuItem { Header = "删除" };
        remove.Click += (_, _) => AppServices.Widgets.Remove(config);

        flyout.Items.Add(up);
        flyout.Items.Add(down);
        if (path.Length > 1)
        {
            var extract = new MenuItem { Header = "移回主组件栏" };
            extract.Click += (_, _) =>
            {
                var roots = WidgetConfig.InDisplayOrder(AppServices.Settings.Widgets).ToList();
                var slot = roots.IndexOf(path[0]);
                if (slot < 0 || !WidgetDrop.Place(roots, config, null, slot + 1, path[0].Row)) return;
                AppServices.Settings.Widgets = roots;
                AppServices.Widgets.Save();
            };
            flyout.Items.Add(extract);
            flyout.Items.Add(copy);
            flyout.Items.Add(remove);
            return flyout;
        }
        flyout.Items.Add(RowAction("移到上一行", currentRow > 0 ? rows[currentRow - 1] : null, currentRow > 0));
        flyout.Items.Add(RowAction("移到下一行", currentRow >= 0 && currentRow + 1 < rows.Length ? rows[currentRow + 1] : null, currentRow >= 0 && currentRow + 1 < rows.Length));
        flyout.Items.Add(RowAction("移到新的一行", null, currentRow < rows.Length - 1 || sorted.Count(w => w.Row == config.Row) > 1));
        flyout.Items.Add(new Separator());
        flyout.Items.Add(copy);
        flyout.Items.Add(new Separator());
        flyout.Items.Add(remove);
        return flyout;
    }

    internal static StackPanel BuildQuickProperties(WidgetConfig config, Action close)
    {
        var panel = new StackPanel { Spacing = 8, Margin = new Thickness(8, 4, 8, 12) };
        void Change(Action update)
        {
            if (WidgetConfig.PathTo(AppServices.Settings.Widgets, config).Length == 0) { close(); return; }
            update(); AppServices.SaveSettings();
        }
        void Toggle(string name, bool enabled, Action<bool> assign)
        {
            var row = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), ColumnSpacing = 12 };
            row.Children.Add(new TextBlock { Text = name, VerticalAlignment = VerticalAlignment.Center });
            var control = new ToggleSwitch { IsChecked = enabled, OnContent = "开", OffContent = "关" };
            Grid.SetColumn(control, 1); row.Children.Add(control);
            Avalonia.Automation.AutomationProperties.SetName(control, name);
            control.IsCheckedChanged += (_, _) => Change(() => assign(control.IsChecked == true));
            panel.Children.Add(row);
        }
        Toggle("启用该组件", config.IsEnabled, v => config.IsEnabled = v);
        switch (config.Type)
        {
            case "clock": Toggle("显示秒数", config.ShowSeconds, v => config.ShowSeconds = v); break;
            case "schedule": Toggle("淡化已上的课", config.FadeCompletedClasses, v => config.FadeCompletedClasses = v); break;
            case "nextclass": Toggle("显示下一节课", config.ShowNextClass, v => config.ShowNextClass = v); break;
            case "countdown": Toggle("使用强调色", config.UseCountdownAccent, v => config.UseCountdownAccent = v); break;
            case "text":
                var text = new TextBox { Text = config.Text, Watermark = "文本内容", MaxWidth = 280 };
                Avalonia.Automation.AutomationProperties.SetName(text, "文本内容");
                void SaveText() { if (config.Text != text.Text) Change(() => config.Text = text.Text ?? ""); }
                text.LostFocus += (_, _) => SaveText();
                text.KeyDown += (_, e) => { if (e.Key == Key.Enter) { SaveText(); e.Handled = true; } };
                panel.Children.Add(text); break;
        }
        QuickSlider(panel, "组件字号", .6, 2, .05, () => config.FontScale, v => Change(() => config.FontScale = v));
        QuickSlider(panel, "组件不透明度", 0, 1, .01, () => config.Presentation?.Opacity ?? 1, v => Change(() =>
        {
            var style = (config.Presentation ?? new()) with { Opacity = v };
            config.Presentation = style == new WidgetPresentation() ? null : style;
        }));
        var all = new Button { Content = "全部组件设置", HorizontalAlignment = HorizontalAlignment.Stretch };
        all.Click += (_, _) => { close(); App.EditWidget(config); };
        panel.Children.Add(all); return panel;
    }

}
