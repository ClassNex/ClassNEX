using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using ClassNex.Models;
using ClassNex.Services;
using ClassNex.Styles;
using ClassNex.Widgets;

namespace ClassNex.Views;

public partial class WidgetCanvasWindow : Window
{
    private static readonly FontFamily FluentIcons = new("avares://ClassNex/Assets/NotificationFonts/#FluentSystemIcons-Resizable");
    private readonly MainWindow _classroom;
    private readonly DispatcherTimer _clock = new() { Interval = TimeSpan.FromSeconds(1) };
    private readonly ScaleTransform _sceneScale = new();
    private readonly List<(WidgetConfig Config, int Row, WidgetBase View)> _presenters = [];
    private readonly WidgetLayoutPresetStore _presets = new(Path.Combine(SettingsService.DataDirectory, "WidgetLayoutPresets.json"));
    private WidgetConfig? _selected, _properties;
    private bool _closed, _collapsed, _forceLayout, _compact;
    private int _queued;
    private double _zoom = 1;
    private Vector _pan;
    private IPointer? _panPointer;
    private Point _panStart;
    private Vector _originalPan;
    private Control? _drawerSource;

    public WidgetCanvasWindow() : this(null!) { }
    internal WidgetCanvasWindow(MainWindow classroom)
    {
        _classroom = classroom;
        InitializeComponent();
        Scene.RenderTransform = _sceneScale;
        Scene.SizeChanged += (_, _) => PositionScene();
        Scene.LayoutUpdated += (_, _) => PositionCommands();
        Surface.SizeChanged += (_, _) => { ArrangeControls(); PositionScene(); };
        Viewport.PointerWheelChanged += ZoomWheel;
        Viewport.PointerPressed += PanPressed;
        Viewport.PointerMoved += PanMoved;
        Viewport.PointerReleased += (_, e) => { if (e.Pointer == _panPointer) e.Pointer.Capture(null); };
        Viewport.PointerCaptureLost += (_, e) => { if (e.Pointer == _panPointer) _panPointer = null; };
        _clock.Tick += (_, _) => RefreshPreviews();
        ActualThemeVariantChanged += ThemeChanged;
        Activated += (_, _) => { if (!_closed) LoadPresetsLabel(); };
        PropertyChanged += (_, e) => { if (e.Property == WindowStateProperty && IsVisible) UpdateClock(); };
        NewLine.Content = IconText("\uE00D", "新主界面行");
        CloseDrawerButton.Content = Glyph("\uE671");
        SetToolbar(false);
        WireDrop(NewLine, () => (NextRow(), (WidgetConfig?)null, false));
    }

    protected override void OnOpened(EventArgs e)
    {
        base.OnOpened(e);
        AppServices.SettingsChanged += SettingsChanged;
        AppServices.Widgets.Changed += SettingsChanged;
        AppServices.Schedule.ProfileChanged += ScheduleChanged;
        AppServices.TimeLayout.Changed += ScheduleChanged;
        LoadPresetsLabel();
        RebuildLines(); ArrangeControls(); UpdateClock(); Viewport.Focus();
    }

    protected override void OnClosed(EventArgs e)
    {
        _closed = true; _clock.Stop();
        AppServices.SettingsChanged -= SettingsChanged;
        AppServices.Widgets.Changed -= SettingsChanged;
        AppServices.Schedule.ProfileChanged -= ScheduleChanged;
        AppServices.TimeLayout.Changed -= ScheduleChanged;
        ActualThemeVariantChanged -= ThemeChanged;
        CloseDrawer();
        base.OnClosed(e);
    }

    private void UpdateClock() { if (!_closed && WindowState != WindowState.Minimized) _clock.Start(); else _clock.Stop(); }
    private void ThemeChanged(object? sender, EventArgs e) { _forceLayout = true; SettingsChanged(); }
    private void ScheduleChanged() => SettingsChanged();
    private void SettingsChanged()
    {
        if (Interlocked.Exchange(ref _queued, 1) != 0) return;
        Dispatcher.UIThread.Post(() =>
        {
            Interlocked.Exchange(ref _queued, 0);
            if (_closed) return;
            var configs = WidgetConfig.InDisplayOrder(AppServices.Widgets.Widgets).Where(w => WidgetRegistry.Find(w.Type) != null);
            if (_forceLayout || !configs.Select(w => (w, w.Row)).SequenceEqual(_presenters.Select(p => (p.Config, p.Row)))) RebuildLines();
            else { foreach (var p in _presenters) p.View.ApplyPresentation(); RefreshPreviews(); }
            if (_properties != null && !AppServices.Settings.Widgets.Contains(_properties)) CloseDrawer();
            PositionScene();
        }, DispatcherPriority.Loaded);
    }

    private void RefreshPreviews()
    {
        var now = AppServices.ClassroomNow;
        var today = AppServices.Day.Read(now);
        var context = new WidgetContext { Now = now, Settings = AppServices.Settings, Profile = AppServices.Schedule.Profile,
            Today = today, CountdownText = AppServices.Time.GetCountdownText(today.Slots, now.TimeOfDay) };
        foreach (var p in _presenters)
        {
            p.View.Refresh(context);
            if (_cells.TryGetValue(p.Config, out var cell))
            {
                cell.Host.Opacity = p.Config.IsEnabled ? 1 : .55;
                cell.Placeholder.IsVisible = !p.View.DisplayView.IsVisible;
            }
        }
    }

    internal static TextBlock Glyph(string glyph, double size = 16) => new() { Text = glyph, FontFamily = FluentIcons, FontSize = size,
        VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
    internal static StackPanel IconText(string glyph, string? caption, double size = 16)
    {
        var panel = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4, VerticalAlignment = VerticalAlignment.Center };
        panel.Children.Add(Glyph(glyph, size));
        if (caption != null) panel.Children.Add(new TextBlock { Text = caption, TextTrimming = TextTrimming.CharacterEllipsis, MaxWidth = 120, VerticalAlignment = VerticalAlignment.Center });
        return panel;
    }
    private string _activePreset = "Default";
    private void SetToolbar(bool compact)
    {
        void Set(Button button, string icon, string text)
        {
            button.Content = IconText(icon, compact && button != FinishButton ? null : text);
            ToolTip.SetTip(button, text);
        }
        Set(ResetView, "\uE12F", "重置视图"); Set(AppearanceButton, "\uE51E", "外观"); Set(LibraryButton, "\uE071", "添加组件");
        Set(PresetsButton, "\uE699", _activePreset); Set(FinishButton, "\uE424", "完成");
    }
    private void ArrangeControls()
    {
        var compact = Surface.Bounds.Width < 540;
        if (compact != _compact) { _compact = compact; SetToolbar(compact); }
        MainDrawer.Width = Math.Min(960, Math.Max(0, Surface.Bounds.Width));
        MainDrawer.Height = _collapsed ? 40 : Math.Max(40, Math.Floor(Surface.Bounds.Height * .5));
        OperateArea.Margin = new Thickness(0, 0, 0, Math.Min(64, Surface.Bounds.Height * .1));
    }
    private void PositionScene()
    {
        double scale = _zoom * Math.Clamp(AppServices.Settings.EffectiveScale, .4, 5);
        _sceneScale.ScaleX = _sceneScale.ScaleY = scale;
        var size = Scene.Bounds.Size;
        Canvas.SetLeft(Scene, (Viewport.Bounds.Width - size.Width * scale) / 2 + _pan.X);
        Canvas.SetTop(Scene, (Viewport.Bounds.Height - size.Height * scale) / 2 + _pan.Y);
    }
    private void ZoomWheel(object? sender, PointerWheelEventArgs e)
    {
        if (e.Delta.Y == 0) return;
        var next = Math.Clamp(_zoom * Math.Pow(1.2, e.Delta.Y), .5, 3);
        if (next != _zoom)
        {
            var point = e.GetPosition(Viewport) - new Point(Viewport.Bounds.Width / 2, Viewport.Bounds.Height / 2);
            _pan = point - (point - _pan) * (next / _zoom);
            _zoom = next; PositionScene();
        }
        e.Handled = true;
    }
    private void PanPressed(object? sender, PointerPressedEventArgs e)
    {
        if (e.Handled) return;
        var pt = e.GetCurrentPoint(Viewport);
        if (e.Source != Viewport && !pt.Properties.IsMiddleButtonPressed || !(pt.Properties.IsMiddleButtonPressed || pt.Properties.IsLeftButtonPressed)) return;
        Select(null); _panStart = pt.Position; _originalPan = _pan; _panPointer = e.Pointer; e.Pointer.Capture(Viewport); Viewport.Focus(); e.Handled = true;
    }
    private void PanMoved(object? sender, PointerEventArgs e)
    {
        if (e.Pointer != _panPointer) return;
        _pan = _originalPan + (e.GetPosition(Viewport) - _panStart); PositionScene(); e.Handled = true;
    }
    private void ResetClick(object? s, RoutedEventArgs e) { _zoom = 1; _pan = default; PositionScene(); }
    private void FinishClick(object? s, RoutedEventArgs e) => Close();
    private void LibraryClick(object? s, RoutedEventArgs e) => ShowLibrary(null, LibraryButton);
    private void NewLineClick(object? s, RoutedEventArgs e) => ShowLibrary(NextRow(), NewLine);
    private void AppearanceClick(object? s, RoutedEventArgs e) => ShowAppearance();
    internal void ShowAppearance() => OpenDrawer("外观", new ScrollViewer { Content = _classroom.BuildQuickAppearance(CloseDrawer) }, AppearanceButton);
    private void ShowLibrary(int? row, Control source)
    {
        var library = new WidgetLibraryPanel(row.HasValue);
        library.DragStateChanged += dragging =>
        {
            if (_closed || !MainDrawer.IsVisible || !ReferenceEquals(DrawerContent.Content, library)) return;
            _collapsed = dragging;
            SetDrawerState();
        };
        library.AddRequested += type => { AddWidget(type, row ?? _selected?.Row ?? LastRow(), null, false); CloseDrawer(); };
        OpenDrawer("组件库", library, source);
    }
    private void OpenProperties(WidgetConfig config, Control source)
    {
        OpenDrawer(WidgetRegistry.DisplayNameOf(config.Type), new ScrollViewer { Content = MainWindow.BuildQuickProperties(config, CloseDrawer) }, source);
        _properties = config;
    }
    private void OpenDrawer(string title, Control content, Control source)
    {
        _properties = null; _drawerSource = source; DrawerTitle.Text = title; DrawerContent.Content = content;
        _collapsed = false; MainDrawer.IsVisible = true; SetDrawerState(); CloseDrawerButton.Focus();
    }
    private void SetDrawerState()
    {
        DrawerContent.IsVisible = !_collapsed;
        var label = _collapsed ? "展开" : "收起";
        CollapseButton.Content = Glyph(_collapsed ? "\uEC5E" : "\uEC5C"); ToolTip.SetTip(CollapseButton, label); AutomationProperties.SetName(CollapseButton, label);
        OperateArea.IsVisible = _collapsed || !MainDrawer.IsVisible; ArrangeControls();
    }
    private void CollapseClick(object? s, RoutedEventArgs e) { _collapsed = !_collapsed; SetDrawerState(); }
    private void CloseDrawerClick(object? s, RoutedEventArgs e) => CloseDrawer();
    internal void CloseDrawer()
    {
        MainDrawer.IsVisible = false; DrawerContent.Content = null; _properties = null; _collapsed = false; OperateArea.IsVisible = true;
        if (!_closed) { if (_drawerSource?.IsAttachedToVisualTree() == true) _drawerSource.Focus(); else Viewport.Focus(); }
        _drawerSource = null;
    }
    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (!e.Handled && e.Key == Key.Escape) { if (MainDrawer.IsVisible) CloseDrawer(); else if (_selected != null) Select(null); else Close(); e.Handled = true; }
        base.OnKeyDown(e);
    }
}
