using System.Text.Json;
using ClassNex.Services;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Markup;
using static ClassNex.WinUI.NativeSettingsKeys;

namespace ClassNex.WinUI;

public sealed partial class NativeSettingsWindow
{
    private sealed record HomeLink(string Key, string Title, string Route, string Glyph, string Description, string? Target = null);
    private sealed record HomePreferences(string[]? Featured, string[]? Favorites);
    private static readonly HomeLink[] Links =
    [
        new("profile", "编辑档案", "profile", "\uE787", "打开独立的档案编辑器"),
        new("editor", "编辑主界面", EditOverlay, "\uE70F", "在桌面上编辑组件布局"),
        new("swap", "临时调课", "profile", "\uE8AB", "更改指定日期的安排，保留常规课表", "ProfileSwap"),
        new("widgets", "组件布局", "widget-layout", "\uECA5", "添加、移除和排列桌面上的组件"),
        new("notification", "上下课提醒", "reminder-rules", "\uEA8F", "调整课前准备、上课和课间提醒"),
        new("plugins", "插件市场", "plugins", "\uE74C", "查看和管理插件"),
        new("basic", "启动与托盘", "startup", "\uE7E8", "设置开机自启和托盘菜单"),
        new("appearance", "调整课表外观", "appearance", "\uE790", "更改字号、透明度和缩放"),
        new("window", "调整窗口行为", "window", "\uE737", "管理置顶、鼠标穿透和排列方向"),
        new("account", "管理账户", "account", "\uE77B", "登录或切换 ClassNEX ID"),
        new("nex", "设置课堂助手", "nex-assistant", "\uE945", "打开 NEX 对话或调整助手权限"),
        new("about", "查看版本信息", "about", "\uE946", "查看 ClassNEX 版本和开源许可")
    ];
    private readonly List<string> _features = ["notification", "widgets", "plugins", "profile", "editor", "swap"];
    private bool _preferencesRead;
    private Action? _refreshHomeCourse;
    private Microsoft.UI.Dispatching.DispatcherQueueTimer? _homeClock;

    private void SetHomeClock(bool enabled)
    {
        if (!enabled || _refreshHomeCourse == null) { _homeClock?.Stop(); if (!enabled) _refreshHomeCourse = null; return; }
        if (_homeClock == null)
        {
            _homeClock = DispatcherQueue.CreateTimer();
            _homeClock.Interval = TimeSpan.FromMinutes(1);
            _homeClock.Tick += (clock, _) =>
            {
                if (!_closed && AppWindow.IsVisible) _refreshHomeCourse?.Invoke();
                else clock.Interval = TimeSpan.FromMinutes(1);
            };
        }
        _homeClock.Start();
    }

    private void HomePage()
    {
        LoadHomePreferences();
        _body.Children.Add(HomeBanner());
        var grid = new Grid { ColumnSpacing = 12, RowSpacing = 12 };
        Identify(grid, "HomeCards", "主页设置");
        var left = new StackPanel { Spacing = 12 };
        var right = new StackPanel { Spacing = 12 };
        grid.Children.Add(left); grid.Children.Add(right);
        grid.ColumnDefinitions.Add(new()); grid.RowDefinitions.Add(new() { Height = GridLength.Auto });
        grid.RowDefinitions.Add(new() { Height = GridLength.Auto }); Grid.SetRow(right, 1);
        grid.SizeChanged += (_, args) =>
        {
            var wide = args.NewSize.Width >= 660;
            if (wide == (grid.ColumnDefinitions.Count == 2)) return;
            if (wide) grid.ColumnDefinitions.Add(new()); else grid.ColumnDefinitions.RemoveAt(1);
            Grid.SetColumn(right, wide ? 1 : 0); Grid.SetRow(right, wide ? 0 : 1);
        };
        _body.Children.Add(grid);

        var edit = Target("HomeFeaturesEdit", "自定义主页入口", new Button { Content = new FontIcon { Glyph = "\uE712", FontSize = 16 }, Style = ButtonStyle("SubtleButtonStyle") });
        ToolTipService.SetToolTip(edit, "自定义主页入口");
        var recommended = HomeGroup(left, "推荐设置", "常用的课堂设置", edit);
        var quick = HomeGroup(left, "快捷操作");
        var shortcuts = new StackPanel(); var actions = new StackPanel();
        recommended.Children.Add(shortcuts); quick.Children.Add(actions);
        void Arrange()
        {
            shortcuts.Children.Clear(); actions.Children.Clear();
            foreach (var link in Links) _targets.Remove("Feature_" + link.Key);
            foreach (var key in _features)
            {
                var link = Links.Single(item => item.Key == key);
                var external = link.Route is "profile" or EditOverlay;
                var button = HomeLinkRow("Feature_" + key, link.Glyph, link.Title, () =>
                {
                    if (link.Route == EditOverlay) _bridge.Command(EditOverlay);
                    else Navigate(link.Route, link.Target);
                }, external);
                AutomationProperties.SetHelpText(button, link.Description);
                (external ? actions : shortcuts).Children.Add(button);
            }
        }
        edit.Click += (_, _) => ConfigureFeatures(edit, Arrange);
        Arrange();
        recommended.Children.Add(HomeRow("\uE7ED", "允许课堂提醒", BoundSwitch("HomeReminders", "允许课堂提醒", s => s.AllowNotification, (s, v) => s.AllowNotification = v)));
        quick.Children.Add(HomeRow("\uE7F4", "显示主界面", BoundSwitch("HomeVisible", "显示主界面", s => s.IsMainWindowVisible, (s, v) => s.IsMainWindowVisible = v)));
        var appearance = HomeGroup(right, "个性化你的主界面");
        appearance.Children.Add(HomeSwatches());
        appearance.Children.Add(HomeRow("\uE790", "颜色模式", ThemeSelector("HomeTheme", "颜色模式")));
        appearance.Children.Add(HomeLinkRow("HomeAppearance", "\uE771", "更多外观设置", () => NavigateTo("appearance")));
        HomeAccount(HomeGroup(right, "ClassNEX ID"));
        SetHomeClock(true);
    }

    private static StackPanel HomeGroup(StackPanel column, string title, string? description = null, Button? action = null)
    {
        var card = new Grid { Style = SettingSurface, CornerRadius = new CornerRadius(8) };
        var rows = new StackPanel(); card.Children.Add(rows); column.Children.Add(card);
        var header = new Grid { Margin = new Thickness(20, 18, 20, 16) };
        var labels = new StackPanel { Spacing = 5 };
        labels.Children.Add(Text(title, "SubtitleTextBlockStyle"));
        if (description != null) labels.Children.Add(SettingCaption(description));
        header.Children.Add(labels);
        if (action != null)
        {
            labels.Margin = new Thickness(0, 0, 40, 0);
            action.HorizontalAlignment = HorizontalAlignment.Right;
            action.VerticalAlignment = VerticalAlignment.Center;
            header.Children.Add(action);
        }
        rows.Children.Add(header);
        return rows;
    }

    private static Style? _homeRowStyle;
    private static Grid HomeRow(string glyph, string title, FrameworkElement trailing)
    {
        _homeRowStyle ??= (Style)XamlReader.Load("""
            <Style xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" TargetType="Grid">
              <Setter Property="BorderBrush" Value="{ThemeResource DividerStrokeColorDefaultBrush}"/>
              <Setter Property="BorderThickness" Value="0,1,0,0"/>
            </Style>
            """);
        var row = new Grid { Style = _homeRowStyle, MinHeight = 62, ColumnSpacing = 14, Padding = new Thickness(20, 10, 20, 10) };
        row.ColumnDefinitions.Add(new() { Width = new GridLength(22) });
        row.ColumnDefinitions.Add(new()); row.ColumnDefinitions.Add(new() { Width = GridLength.Auto });
        row.Children.Add(new FontIcon { Glyph = glyph, FontSize = 19, VerticalAlignment = VerticalAlignment.Center });
        var label = Text(title); Grid.SetColumn(label, 1); row.Children.Add(label);
        if (trailing is ToggleSwitch toggle) trailing = TrailingSwitch(toggle, AutomationProperties.GetAutomationId(toggle));
        trailing.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(trailing, 2); row.Children.Add(trailing);
        return row;
    }

    private Button HomeLinkRow(string id, string glyph, string title, Action open, bool external = false)
    {
        var arrow = new FontIcon { Glyph = external ? "\uE8A7" : "\uE76C", FontSize = 12 };
        var link = Target(id, title, new Button { Style = ButtonStyle("SubtleButtonStyle"), Padding = new Thickness(0),
            HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Stretch,
            CornerRadius = new CornerRadius(0), BorderThickness = new Thickness(0), Content = HomeRow(glyph, title, arrow) });
        link.Click += (_, _) => open();
        return link;
    }

    private void HomeAccount(StackPanel group)
    {
        var row = new Grid { Margin = new Thickness(20, 0, 20, 20), ColumnSpacing = 12 };
        row.ColumnDefinitions.Add(new() { Width = GridLength.Auto }); row.ColumnDefinitions.Add(new());
        var photo = new PersonPicture { Width = 44, Height = 44 };
        var updatePhoto = BindPhoto(photo);
        row.Children.Add(photo);
        var name = Text(""); var email = SettingCaption("");
        name.TextTrimming = email.TextTrimming = TextTrimming.CharacterEllipsis;
        name.TextWrapping = email.TextWrapping = TextWrapping.NoWrap;
        var details = new StackPanel { Spacing = 2, VerticalAlignment = VerticalAlignment.Center, Children = { name, email } };
        Grid.SetColumn(details, 1); row.Children.Add(details); group.Children.Add(row);
        var login = Target("HomeLogin", "登录 ClassNEX ID", new Button { Content = "登录", MinWidth = 92, Margin = new Thickness(20, 0, 20, 20) });
        login.Click += (_, _) => _bridge.Command(Login);
        var manage = HomeLinkRow("HomeManageAccount", "\uE77B", "管理账户", () => NavigateTo("account"));
        group.Children.Add(login); group.Children.Add(manage);
        _bindings.Add(_ =>
        {
            var account = _bridge.Status(AccountName);
            var signedIn = !string.IsNullOrWhiteSpace(account);
            name.Text = signedIn ? account : "未登录";
            email.Text = signedIn ? _bridge.Status(AccountEmail) : "使用 ClassNEX ID 登录";
            email.Visibility = email.Text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
            login.Visibility = signedIn ? Visibility.Collapsed : Visibility.Visible;
            manage.Visibility = signedIn ? Visibility.Visible : Visibility.Collapsed;
            updatePhoto();
        });
    }

    private void ConfigureFeatures(FrameworkElement owner, Action refresh)
    {
        var panel = new StackPanel { Spacing = 4, Padding = new Thickness(6) };
        var toggles = new List<ToggleSwitch>();
        foreach (var link in Links)
        {
            var toggle = new ToggleSwitch { OnContent = "开", OffContent = "关", IsOn = _features.Contains(link.Key) };
            Identify(toggle, "ShowFeature_" + link.Key, link.Title);
            toggles.Add(toggle);
            toggle.IsEnabled = !toggle.IsOn || _features.Count > 1;
            toggle.Toggled += (_, _) =>
            {
                if (toggle.IsOn && !_features.Contains(link.Key)) _features.Add(link.Key);
                else if (!toggle.IsOn && _features.Count > 1) _features.Remove(link.Key);
                foreach (var item in toggles) item.IsEnabled = !item.IsOn || _features.Count > 1;
                SaveHomePreferences(); refresh();
            };
            panel.Children.Add(MakeSettingRow(link.Title, "", toggle, false));
        }
        var available = owner.XamlRoot.Size;
        var scroll = new ScrollViewer { Content = panel, Width = Math.Clamp(available.Width - 64, 140, 316), MaxHeight = Math.Clamp(available.Height - 80, 100, 380),
            HorizontalScrollMode = ScrollMode.Disabled, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, HorizontalContentAlignment = HorizontalAlignment.Stretch };
        new Flyout { Content = scroll }.ShowAt(owner);
    }

    private static string HomePrefsPath => Path.Combine(SettingsService.DataDirectory, "SettingsHome.json");
    private void LoadHomePreferences()
    {
        if (_preferencesRead) return;
        _preferencesRead = true;
        try
        {
            if (!File.Exists(HomePrefsPath)) return;
            var prefs = JsonSerializer.Deserialize<HomePreferences>(File.ReadAllText(HomePrefsPath));
            if (prefs == null) return;
            static bool Known(string key) => Links.Any(x => x.Key == key);
            var saved = prefs.Featured?.Where(Known).Distinct().ToArray();
            if (saved is { Length: > 0 }) { _features.Clear(); _features.AddRange(saved); }
            foreach (var key in prefs.Favorites ?? [])
                if (Known(key) && !_features.Contains(key)) _features.Add(key);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException) { }
    }

    private void SaveHomePreferences()
    {
        try
        {
            SettingsService.EnsureDataDirectory();
            File.WriteAllText(HomePrefsPath + ".tmp", JsonSerializer.Serialize(new HomePreferences([.. _features], null)));
            File.Move(HomePrefsPath + ".tmp", HomePrefsPath, true);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
    }

}
