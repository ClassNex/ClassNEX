using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Layout;
using ClassNex.Models;
using ClassNex.Services;

namespace ClassNex.Views;

public partial class WidgetCanvasWindow
{
    private static string PresetLabel(string name) => name == "默认方案" ? "Default" : name;
    private void LoadPresetsLabel()
    {
        try { _activePreset = PresetLabel(_presets.Read(AppServices.Settings.Widgets).Active); }
        catch (Exception e) when (PresetError(e)) { _activePreset = "配置方案"; }
        SetToolbar(_compact);
    }
    private static bool PresetError(Exception e) => e is InvalidDataException or IOException or UnauthorizedAccessException or InvalidOperationException or ArgumentException or NotSupportedException;
    private void PresetsClick(object? s, RoutedEventArgs e) => ShowPresets();
    private void ShowPresets()
    {
        var entries = new StackPanel { Spacing = 4, Margin = new Thickness(8, 4, 8, 12), HorizontalAlignment = HorizontalAlignment.Stretch };
        var message = new TextBlock { TextWrapping = Avalonia.Media.TextWrapping.Wrap, IsVisible = false };
        void Run(Action change)
        {
            try { change(); LoadPresetsLabel(); ShowPresets(); }
            catch (Exception error) when (PresetError(error)) { message.Text = error.Message; message.IsVisible = true; }
        }
        OpenDrawer("配置方案", new ScrollViewer { Content = entries, MaxWidth = 560 }, PresetsButton);
        entries.Children.Add(message);
        WidgetLayoutPresetIndex index;
        try { index = _presets.Read(AppServices.Settings.Widgets); }
        catch (Exception error) when (PresetError(error))
        {
            message.Text = error.Message; message.IsVisible = true;
            var again = new Button { Content = "重试" }; again.Click += (_, _) => ShowPresets(); entries.Children.Add(again); return;
        }
        void Install(List<WidgetConfig> widgets)
        {
            var previous = AppServices.Settings.Widgets;
            try { AppServices.Settings.Widgets = widgets; AppServices.Widgets.Save(); _emptyRows.Clear(); _selected = null; _forceLayout = true; }
            catch { AppServices.Settings.Widgets = previous; throw; }
        }
        foreach (var name in index.Names)
        {
            var choice = new RadioButton { Content = PresetLabel(name), GroupName = "WidgetLayoutPreset", IsChecked = name == index.Active };
            choice.Click += (_, _) => { if (name != index.Active) Run(() => _presets.Switch(index.Active, name, AppServices.Settings.Widgets, Install)); };
            var row = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") }; row.Children.Add(choice);
            if (name != index.Active)
            {
                var confirm = new Button { Content = "确认删除" }; var flyout = new Flyout { Content = confirm };
                var remove = new Button { Content = Glyph("\uE61D"), Flyout = flyout, Classes = { "editor-tool" } };
                ToolTip.SetTip(remove, "删除此方案"); Avalonia.Automation.AutomationProperties.SetName(remove, "删除" + name);
                confirm.Click += (_, _) => { flyout.Hide(); Run(() => _presets.Delete(index.Active, name, AppServices.Settings.Widgets)); };
                Grid.SetColumn(remove, 1); row.Children.Add(remove);
            }
            entries.Children.Add(row);
        }
        var actions = new WrapPanel { Orientation = Orientation.Horizontal };
        void EditName(string label, Action<string> apply)
        {
            var field = new TextBox { Watermark = "方案名称", MaxLength = 64, MinWidth = 190 };
            var ok = new Button { Content = label, HorizontalAlignment = HorizontalAlignment.Right, IsEnabled = false };
            var flyout = new Flyout { Content = new StackPanel { Spacing = 8, Children = { field, ok } } };
            var button = new Button { Content = label, Flyout = flyout, Margin = new Thickness(0, 4, 6, 0) }; actions.Children.Add(button);
            field.TextChanged += (_, _) => ok.IsEnabled = !string.IsNullOrWhiteSpace(field.Text);
            ok.Click += (_, _) => { var name = field.Text?.Trim(); if (string.IsNullOrEmpty(name)) return; flyout.Hide(); Run(() => apply(name)); };
        }
        EditName("新建方案", name => _presets.Create(index.Active, name, AppServices.Settings.Widgets, Install));
        EditName("另存为副本", name => _presets.SaveCopy(index.Active, name, AppServices.Settings.Widgets));
        EditName("重命名", name => _presets.Rename(index.Active, name, AppServices.Settings.Widgets));
        entries.Children.Add(actions);
    }
}
