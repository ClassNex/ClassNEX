namespace ClassNex.Services;

internal sealed partial class NativeDesktop
{
    private readonly Avalonia.Threading.DispatcherTimer _visibilityTimer = new() { Interval = TimeSpan.FromMilliseconds(600) };
    private int _overriddenRules;
    private bool _automaticHide;
    private readonly Avalonia.Threading.DispatcherTimer _wallpaperTimer = new() { Interval = TimeSpan.FromMinutes(1) };
    private (string Path, DateTime Written)? _lastWallpaper;
    private bool _readingWallpaper;

    private void WatchWallpaper()
    {
        var watch = AppServices.Settings.AccentSource == "wallpaper";
        if (_wallpaperTimer.IsEnabled == watch) return;
        _wallpaperTimer.IsEnabled = watch;
        _lastWallpaper = null;
        if (watch) UpdateWallpaper(null, EventArgs.Empty);
    }

    private async void UpdateWallpaper(object? sender, EventArgs args)
    {
        if (_disposed || _readingWallpaper || !_wallpaperTimer.IsEnabled) return;
        _readingWallpaper = true;
        try
        {
            var file = await WinUI.WallpaperAccent.CurrentAsync();
            var stamp = (file.Path, File.GetLastWriteTimeUtc(file.Path));
            if (_lastWallpaper == stamp) return;
            var color = await WinUI.WallpaperAccent.ReadAsync(file);
            if (_disposed || AppServices.Settings.AccentSource != "wallpaper") return;
            _lastWallpaper = stamp;
            if (AppServices.Settings.ExtractedAccent == color) return;
            AppServices.Settings.ExtractedAccent = color;
            AppServices.SaveSettings();
        }
        catch (Exception ex) { System.Diagnostics.Trace.TraceWarning("Wallpaper accent: {0}", ex.Message); }
        finally { _readingWallpaper = false; }
    }

    private int ActiveRules()
    {
        var settings = AppServices.Settings;
        var flags = WindowsOverlay.HideReasons(settings, (_overlay.Screens.ScreenFromWindow(_overlay) ?? _overlay.Screens.Primary)?.Bounds);
        if (settings.HideOnLesson && AppServices.Day.Read(AppServices.ClassroomNow).Current != null) flags |= 1;
        return flags;
    }

    internal void OverrideCurrentHideRule() => _overriddenRules = ActiveRules();

    private void RefreshVisibility(object? sender = null, EventArgs? args = null)
    {
        if (_disposed) return;
        var s = AppServices.Settings;
        var enabled = s.IsOobeCompleted && s.IsMainWindowVisible;
        var evaluate = enabled && (s.HideOnLesson || s.HideOnFullscreen || s.HideOnMaximized || !string.IsNullOrWhiteSpace(s.HideForApps));
        if (_visibilityTimer.IsEnabled != evaluate) _visibilityTimer.IsEnabled = evaluate;
        var flags = evaluate ? ActiveRules() : 0;
        _overriddenRules &= flags;
        var hide = (flags & ~_overriddenRules) != 0 && !_overlay.IsEditMode;
        if (sender != null && hide == _automaticHide) return;
        _automaticHide = hide;
        var show = enabled && !hide;
        if (show == _overlay.IsVisible) return;
        if (show) _overlay.Show(); else _overlay.Hide();
    }

    private void ScheduleChanged() => Enqueue(() => QueueRefresh(true));
    private void SettingsChanged() => Enqueue(() => QueueRefresh(false));
    private void RemoteChanged() => Enqueue(() => QueueRefresh(true));
    private void StatusChanged(string _) => Enqueue(() =>
    {
        if (_settings?.CurrentPageKey is "basic" or "nex" or "home" or "central") _settings.RefreshSettings();
    });

    internal void Enqueue(Action action)
    {
        if (_disposed) return;
        if (_queue.HasThreadAccess) action();
        else _queue.TryEnqueue(() => { if (!_disposed) action(); });
    }

    private void QueueRefresh(bool controls)
    {
        _refreshSettings |= controls;
        if (_refreshQueued) return;
        _refreshQueued = true;
        _queue.TryEnqueue(() =>
        {
            _refreshQueued = false;
            if (_disposed) return;
            var refresh = _refreshSettings;
            _refreshSettings = false;
            var previous = _applied;
            _applied = Applied.Read();
            var themeChanged = previous.Theme != _applied.Theme || previous.Accent != _applied.Accent;
            if (themeChanged) App.ApplyTheme(_applied.Theme);
            WatchWallpaper();
            if (previous.Startup != _applied.Startup) StartupRegistry.SetRunAtStartup(_applied.Startup);
            if (previous.Protocol != _applied.Protocol) StartupRegistry.SetUrlProtocol(_applied.Protocol);
            if (previous.Voice != _applied.Voice)
            {
                if (_applied.Voice) AppServices.NexVoice?.Start(); else AppServices.NexVoice?.Stop();
            }
            if (previous.Edge != _applied.Edge || previous.Side != _applied.Side) AppServices.NexVoice?.RefreshEdgeBar();
            RefreshVisibility();
            if (refresh || themeChanged) _settings?.RefreshSettings();
        });
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _wallpaperTimer.Stop(); _wallpaperTimer.Tick -= UpdateWallpaper;
        _visibilityTimer.Stop(); _visibilityTimer.Tick -= RefreshVisibility;
        AppServices.SettingsChanged -= SettingsChanged;
        AppServices.ManagedSettingsApplied -= RemoteChanged;
        AppServices.Schedule.ProfileChanged -= ScheduleChanged;
        AppServices.Schedule.Saved -= ScheduleChanged;
        AppServices.TimeLayout.Changed -= ScheduleChanged;
        AppServices.Widgets.Changed -= RemoteChanged;
        AccountService.Changed -= RemoteChanged;
        if (AppServices.Plugins is { } plugins) plugins.Changed -= RemoteChanged;
        if (AppServices.Management is { } management) management.StatusChanged -= StatusChanged;
        if (AppServices.NexVoice is { } voice) voice.StatusChanged -= StatusChanged;
        _settings?.Close();
    }
}
