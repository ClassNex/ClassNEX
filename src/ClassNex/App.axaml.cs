using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;
using ClassNex.Core.Abstractions;
using ClassNex.Models;
using ClassNex.Services;
using ClassNex.Styles;
using ClassNex.Views;
using AvaloniaFluentUI.Styling;

namespace ClassNex;

public partial class App : Application
{
    private MainWindow? _mainWindow;
    private NativeDesktop? _desktop;
    private ProfileEditorWindow? _profileEditor;
    private LoginWindow? _loginWindow;
    private DesktopRuntime? _runtime;
    private Views.OobeWindow? _oobeWindow;
    private Views.OobeWindow? _oobePreview;
    private Views.NexChatWindow? _nexChatWindow;
    private Services.NexVoiceCoordinator? _nexVoice;

    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        if (DesktopInstance.Current is { Owner: false } && ApplicationLifetime is IClassicDesktopStyleApplicationLifetime duplicate)
        {
            duplicate.Exit += (_, _) => Microsoft.UI.Xaml.Application.Current.Exit();
            duplicate.MainWindow = new Views.InstanceWindow();
            duplicate.MainWindow.Show();
            base.OnFrameworkInitializationCompleted();
            return;
        }
        
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
            LogCrash(e.ExceptionObject as Exception);
        Dispatcher.UIThread.UnhandledException += (_, e) =>
        {
            LogCrash(e.Exception);
            if (AppServices.Settings is { TeachingSafeMode: true, CrashHandlingMode: 1 or 4 } && e.Exception is not OutOfMemoryException) e.Handled = true;
        };
        TaskScheduler.UnobservedTaskException += (_, e) => { LogCrash(e.Exception); e.SetObserved(); };

        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            ApplyCiPalette();
            ApplyTheme(AppServices.Settings.ThemeMode);

            desktop.Exit += (_, args) =>
            {
                DisposeDesktopServices();
                Environment.ExitCode = args.ApplicationExitCode;
                Microsoft.UI.Xaml.Application.Current.Exit();
            };
            if (desktop.Args?.Contains("--preview-migration", StringComparer.Ordinal) == true)
            {
#if DEBUG
                if (IsIsolatedMigrationPreview()) ShowSetup(desktop, OobeMode.StandalonePreview);
                else
#endif
                    desktop.Shutdown(2);
            }
            else if (!AppServices.Settings.IsOobeCompleted) ShowSetup(desktop, OobeMode.FirstRun);
            else StartClassroom(desktop);
            DesktopInstance.Current?.Listen(HandleInstanceCommand);
        }

        base.OnFrameworkInitializationCompleted();
    }

    private void StartClassroom(IClassicDesktopStyleApplicationLifetime desktop)
    {
        if (_mainWindow is null)
        {
            desktop.ShutdownMode = ShutdownMode.OnExplicitShutdown;
#if DEBUG
            if (desktop.Args is ["--review-ui", _] && File.Exists(Path.Combine(AppContext.BaseDirectory, "..", ".classnex-review")))
                AppServices.UseReviewClock(new ClassroomReviewClock());
#endif
            _mainWindow = new MainWindow();
            _desktop = new NativeDesktop(_mainWindow);
            desktop.MainWindow = _mainWindow;
            if (AppServices.Settings.IsMainWindowVisible) _mainWindow.Show();
            _runtime = new DesktopRuntime(_mainWindow, AppServices.SettingsStore, AppServices.Schedule, AppServices.Time,
                AppServices.TimeLayout, AppServices.Widgets, AppServices.Ai, () => AppServices.Settings);
            _runtime.Start();

#if DEBUG
            if (desktop.Args is ["--review-tray"])
            {
                Dispatcher.UIThread.Post(() => _ = ReviewTrayAsync(desktop));
                return;
            }
            if (desktop.Args is ["--review-alpha-plugin"])
            {
                Dispatcher.UIThread.Post(() => _ = VerifyLegacyPluginAsync(desktop));
                return;
            }
            if (desktop.Args is ["--review-account", var issuer, var control])
            {
                _desktop.Connect();
                Dispatcher.UIThread.Post(() => _ = VerifyAccountAsync(issuer, control, desktop));
                return;
            }
            if (desktop.Args is ["--review-ui", var output] &&
                File.Exists(Path.Combine(AppContext.BaseDirectory, "..", ".classnex-review")))
            {
                _desktop.Connect();
                Dispatcher.UIThread.Post(() => _ = ReviewWindowsAsync(output, desktop), DispatcherPriority.Background);
                return;
            }
#endif

            InstallTray(_mainWindow);
            Dispatcher.UIThread.Post(EnsureTrayMenu, DispatcherPriority.Background);

            
            if (AppServices.Settings.IsOobeCompleted)
            {
                _nexVoice = new Services.NexVoiceCoordinator();
                Services.AppServices.NexVoice = _nexVoice;
                if (AppServices.Settings.IsNexVoiceWakeEnabled)
                    DispatcherTimer.RunOnce(() => _nexVoice?.Start(), TimeSpan.FromSeconds(2));
                DispatcherTimer.RunOnce(() => _nexVoice?.RefreshEdgeBar(), TimeSpan.FromSeconds(3));
            }

            
            HandleUrlProtocol(Environment.GetCommandLineArgs());
            _desktop.Connect();

            _desktop.StartVerificationIfRequested();

            DispatcherTimer.RunOnce(() => _mainWindow?.WarmNotificationMask(), TimeSpan.FromSeconds(1));

#if DEBUG
            
            
            if (Environment.GetEnvironmentVariable("CLASSNEX_VERIFY_NOTIFY") == "1")
            {
                DispatcherTimer.RunOnce(() => _runtime?.Notifications.DebugTriggerClassPreparing(),
                    TimeSpan.FromSeconds(3));
                DispatcherTimer.RunOnce(() => _runtime?.Notifications.DebugTriggerClassOn(),
                    TimeSpan.FromSeconds(8));
                DispatcherTimer.RunOnce(() => _runtime?.Notifications.DebugTriggerClassOff(),
                    TimeSpan.FromSeconds(13));
            }
#endif

#if DEBUG
            
            
            
            
            if (Environment.GetEnvironmentVariable("CLASSNEX_VERIFY") == "1")
            {
                Dispatcher.UIThread.Post(() =>
                {
                    WriteVerifyReport();
                    Services.EditorSelfTest.Run();
                }, DispatcherPriority.Background);

                var page = Environment.GetEnvironmentVariable("CLASSNEX_VERIFY_PAGE");
                var wantWindows =
                    Environment.GetEnvironmentVariable("CLASSNEX_VERIFY_WINDOWS") == "1"
                    || !string.IsNullOrWhiteSpace(page)
                    || Environment.GetEnvironmentVariable("CLASSNEX_VERIFY_SEARCH") == "1";

                if (wantWindows)
                {
                    Dispatcher.UIThread.Post(() =>
                    {
                        OpenProfileEditor(0);
                        
                        
                        OpenSettings(page ?? "widgets");
                    }, DispatcherPriority.Background);
                }

                
                if (Environment.GetEnvironmentVariable("CLASSNEX_VERIFY_CHIME") == "1")
                {
                    DispatcherTimer.RunOnce(() => Services.NexChime.PlayWake(), TimeSpan.FromSeconds(2));
                }

                
                var wakeProbe = Environment.GetEnvironmentVariable("CLASSNEX_VERIFY_WAKE");
                if (!string.IsNullOrWhiteSpace(wakeProbe))
                {
                    var wakeTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(4) };
                    wakeTimer.Tick += (_, _) =>
                    {
                        wakeTimer.Stop();
                        _nexVoice?.SimulateWake(wakeProbe);
                    };
                    wakeTimer.Start();
                }

                
                if (Environment.GetEnvironmentVariable("CLASSNEX_VERIFY_MIC") == "1")
                {
                    var micTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(4) };
                    micTimer.Tick += async (_, _) =>
                    {
                        micTimer.Stop();
                        var result = _nexVoice is null ? "语音服务没起来" : await _nexVoice.TestMicrophoneAsync();
                        Services.NexVoiceLog.Write("【自检】麦克风：" + result);
                    };
                    micTimer.Start();
                }

                
                if (Environment.GetEnvironmentVariable("CLASSNEX_VERIFY_EDITMODE") == "1")
                {
                    Dispatcher.UIThread.Post(() => _mainWindow?.EnterEditMode(), DispatcherPriority.Background);
                }

                if (Environment.GetEnvironmentVariable("CLASSNEX_VERIFY_EDITOR") == "1")
                {
                    var editorTab = Environment.GetEnvironmentVariable("CLASSNEX_VERIFY_EDITOR_TAB");
                    var tabIndex = int.TryParse(editorTab, out var parsedTab) ? parsedTab : 0;
                    DispatcherTimer.RunOnce(() => OpenProfileEditor(tabIndex), TimeSpan.FromSeconds(3));
                }

                if (Environment.GetEnvironmentVariable("CLASSNEX_VERIFY_TRAY") == "1")
                {
                    DispatcherTimer.RunOnce(() => ShowTrayMenu(_trayIcon?.IconBounds(), false), TimeSpan.FromSeconds(3));
                }

                if (Environment.GetEnvironmentVariable("CLASSNEX_VERIFY_LOGIN") == "1")
                {
                    DispatcherTimer.RunOnce(OpenLoginWindow, TimeSpan.FromSeconds(3));
                }

                
                var nexProbe = Environment.GetEnvironmentVariable("CLASSNEX_VERIFY_NEX");
                if (!string.IsNullOrWhiteSpace(nexProbe))
                {
                    var probeTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
                    probeTimer.Tick += (_, _) =>
                    {
                        probeTimer.Stop();
                        OpenNexChat();
                        Dispatcher.UIThread.Post(
                            () => _nexChatWindow?.VerifySend(nexProbe),
                            DispatcherPriority.Background);
                    };
                    probeTimer.Start();
                }

                
                
                if (Environment.GetEnvironmentVariable("CLASSNEX_VERIFY_SHOT") == "1")
                {
                    
                    
                    var shotDelay = string.IsNullOrWhiteSpace(
                        Environment.GetEnvironmentVariable("CLASSNEX_VERIFY_NEX"))
                        && string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("CLASSNEX_VERIFY_WAKE"))
                            ? 3
                            : 22;
                    var shotTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(shotDelay) };
                    shotTimer.Tick += (_, _) =>
                    {
                        shotTimer.Stop();
                        if (_mainWindow is not null)
                            SaveWindowShot(_mainWindow, "_shot_main.png");
                        if (_profileEditor is not null)
                            SaveWindowShot(_profileEditor, "_shot_editor.png");
                        if (_oobeWindow is not null)
                            SaveWindowShot(_oobeWindow, "_shot_oobe.png");
                        if (_loginWindow is not null)
                            SaveWindowShot(_loginWindow, "_shot_login.png");
                        if (_nexChatWindow is not null)
                            SaveWindowShot(_nexChatWindow, "_shot_nex.png");
                        if (_nexVoice?.GlowWindow is { IsVisible: true } glow)
                            SaveWindowShot(glow, "_shot_glow.png");
                    };
                    shotTimer.Start();
                }
            }
#endif
        }
    }

    public static FluentAvaloniaTheme? FluentTheme => (FluentAvaloniaTheme?)Current?.Styles[0];

    
    private static void LogCrash(Exception? ex)
    {
        if (ex is null)
            return;

        var path = SettingsService.CrashLogPath;
        try
        {
            Services.SettingsService.EnsureDataDirectory();
            File.AppendAllText(path, $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {ex}\n\n");
        }
        catch
        {
            
        }

        
        try
        {
            if (!AppServices.Settings.TeachingSafeMode)
                return;

            switch (AppServices.Settings.CrashHandlingMode)
            {
                case 0:
                    Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
                    break;
                case 2:
                    if (Environment.GetEnvironmentVariable("CLASSNEX_CRASH_RECOVERY") == "1") return;
                    Environment.SetEnvironmentVariable("CLASSNEX_CRASH_RECOVERY", "1");
                    var exe = Environment.ProcessPath;
                    if (!string.IsNullOrWhiteSpace(exe))
                        DesktopInstance.StartReplacement();
                    Environment.Exit(1);
                    break;
                case 3: Environment.Exit(1); break;
                case 4: Dispatcher.UIThread.Post(() => (Current as App)?._trayIcon?.ReportError()); break;
            }
        }
        catch
        {
            
        }
    }

    
    
    
    
    
    private static void HandleUrlProtocol(string[] args)
    {
        var url = args.FirstOrDefault(a => a.StartsWith("classnex://", StringComparison.OrdinalIgnoreCase));
        if (url is null || Current is not App app)
            return;

        var action = url["classnex://".Length..].Trim('/').ToLowerInvariant();
        switch (action)
        {
            case "profile":
                OpenProfileEditor();
                break;
            case "show":
                app.HandleInstanceCommand(DesktopInstance.Command.Show);
                break;
            case "hide":
                app.HandleInstanceCommand(DesktopInstance.Command.Hide);
                break;
            case "settings":
            default:
                OpenSettings();
                break;
        }
    }

#if DEBUG
    
    private static void WriteVerifyReport()
    {
        try
        {
            var theme = FluentTheme;
            var path = Path.Combine(AppContext.BaseDirectory, "_verify.log");

            File.WriteAllText(path,
                $"CustomAccentColor   = {theme?.CustomAccentColor} (CI 不设自定义色)\n" +
                $"PreferUserAccentColor = {theme?.PreferUserAccentColor} (CI 行为：跟随系统强调色)\n" +
                $"系统强调色(AccentFillColorDefaultBrush) = {CiPalette.AccentBrush()}\n" +
                $"卡片不透明度         = {AppServices.Settings.BackgroundOpacity} (CI 0.5)\n" +
                $"卡片圆角             = {CiPalette.CardCornerRadius} (CI 8)\n" +
                $"课表文件             = {AppServices.TimetablePath}\n" +
                $"科目数 / 课程数      = {AppServices.Schedule.Profile.Subjects.Count} / {AppServices.Schedule.Profile.Schedules.Sum(s => s.Classes.Count)}\n");

            
            try
            {
                var candidates = new[]
                {
                    "CardBackgroundFillColorDefaultBrush", "CardBackgroundFillColorSecondaryBrush",
                    "CardStrokeColorDefaultBrush", "ControlFillColorDefaultBrush", "ControlFillColorSecondaryBrush",
                    "ControlStrokeColorDefaultBrush", "SolidBackgroundFillColorBaseBrush",
                    "SolidBackgroundFillColorSecondaryBrush", "SolidBackgroundFillColorTertiaryBrush",
                    "SubtleFillColorSecondaryBrush", "LayerFillColorDefaultBrush",
                    "TextFillColorPrimaryBrush", "TextFillColorSecondaryBrush",
                    "AccentFillColorDefaultBrush", "TextOnAccentFillColorPrimaryBrush",
                    "DividerStrokeColorDefaultBrush", "SystemAccentColor",
                    "SystemControlHighlightListAccentMediumLowBrush", "SolidColorBackgroundBrush",
                    "SystemControlBackgroundAltHighBrush", "SystemControlForegroundBaseHighBrush",
                };

                var lines = new List<string>();
                foreach (var k in candidates)
                {
                    object? v = null;
                    var ok = Current is not null && Current.TryFindResource(k, out v);
                    lines.Add($"{(ok ? "[有]" : "[无]")} {k}{(ok ? $" = {v}" : "")}");
                }

                File.AppendAllText(path, "\n[主题资源键探针]\n" + string.Join("\n", lines) + "\n");
            }
            catch (Exception ex)
            {
                File.AppendAllText(path, $"\n[探针失败] {ex.Message}\n");
            }

            
            try
            {
                var fam = (FontFamily)Current!.FindResource("AppFontFamily")!;
                var fontLines = new List<string>();
                foreach (var (label, weight) in new[]
                         {
                             ("Normal", FontWeight.Normal),
                             ("Medium", FontWeight.Medium),
                             ("Bold", FontWeight.Bold),
                         })
                {
                    var ok = FontManager.Current.TryGetGlyphTypeface(new Typeface(fam, FontStyle.Normal, weight), out var gt);
                    fontLines.Add($"{label,-6} = {(ok ? $"{gt!.FamilyName} / weight {gt.Weight}" : "未命中（回退系统字体）")}");
                }

                foreach (var name in new[] { "HarmonyOS_Sans_SC_Regular.ttf", "HarmonyOS_Sans_SC_Bold.ttf" })
                {
                    var fileFamily = new FontFamily($"avares://ClassNex/Assets/Fonts/{name}#HarmonyOS Sans SC");
                    if (FontManager.Current.TryGetGlyphTypeface(new Typeface(fileFamily), out var fgt))
                        fontLines.Add($"{name,-20} = {fgt.FamilyName} / weight {fgt.Weight}");
                    else
                        fontLines.Add($"{name,-20} = 加载失败");
                }

                File.AppendAllText(path, "\n[HarmonyOS Sans SC 字体探针]\n" + string.Join("\n", fontLines) + "\n");
            }
            catch (Exception ex)
            {
                File.AppendAllText(path, $"\n[字体探针失败] {ex.Message}\n");
            }
        }
        catch
        {
            
        }
    }
#endif

#if DEBUG
    
    
    
    
    private static void SaveWindowShot(Window window, string fileName)
    {
        try
        {
            var width = (int)Math.Ceiling(window.Bounds.Width);
            var height = (int)Math.Ceiling(window.Bounds.Height);
            if (width <= 0 || height <= 0)
                return;

            var target = new Avalonia.Media.Imaging.RenderTargetBitmap(
                new PixelSize(width, height), new Vector(96, 96));
            target.Render(window);
            target.Save(Path.Combine(AppContext.BaseDirectory, fileName));
            target.Dispose();
        }
        catch (Exception ex)
        {
            LogCrash(ex);
        }
    }
#endif

    
    
    
    
    private static void ApplyCiPalette()
    {
        if (Current is null)
            return;

        Current.Resources["CiCardOpacity"] = CiPalette.CardOpacity;
        Current.Resources["CiCardCornerRadius"] = CiPalette.CardCornerRadius;
        Current.Resources["CiSecondary"] = CiPalette.Secondary;
        Current.Resources["CiNeutralDark"] = CiPalette.NeutralDark;
        Current.Resources["CiOverlaySubtle"] = CiPalette.OverlaySubtle;
        Current.Resources["CiOverlayMedium"] = CiPalette.OverlayMedium;
        Current.Resources["CiHighlight"] = CiPalette.Highlight;
    }

    private static IClassicDesktopStyleApplicationLifetime? Lifetime =>
        Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime;

    
    public static void ApplyTheme(string mode)
    {
        var theme = FluentTheme;
        if (theme is null || Current is null)
            return;

        Color? accent = AppServices.Settings.EffectiveAccent is { } text && Color.TryParse(text, out var color) ? color : null;
        if (theme.PreferUserAccentColor == accent.HasValue) theme.PreferUserAccentColor = !accent.HasValue;
        if (theme.CustomAccentColor != accent) theme.CustomAccentColor = accent;

        switch (mode)
        {
            case "light":
                theme.PreferSystemTheme = false;
                Current.RequestedThemeVariant = ThemeVariant.Light;
                break;
            case "dark":
                theme.PreferSystemTheme = false;
                Current.RequestedThemeVariant = ThemeVariant.Dark;
                break;
            default:
                Current.RequestedThemeVariant = ThemeVariant.Default;
                theme.PreferSystemTheme = true;
                break;
        }
    }

    

    private bool HandleInstanceCommand(DesktopInstance.Command action)
    {
        if (action == DesktopInstance.Command.Restart) return true;
        if (_mainWindow is not { } window) { _oobeWindow?.Activate(); return false; }
        switch (action)
        {
            case DesktopInstance.Command.Settings: OpenSettings(); return true;
            case DesktopInstance.Command.Profile: OpenProfileEditor(); return true;
            case DesktopInstance.Command.Show: _desktop?.OverrideCurrentHideRule(); window.ShowClassroom(); break;
            case DesktopInstance.Command.Hide: window.Hide(); break;
            default: return false;
        }
        AppServices.Settings.IsMainWindowVisible = action == DesktopInstance.Command.Show;
        AppServices.SaveSettings();
        return window.IsVisible == AppServices.Settings.IsMainWindowVisible;
    }

    public static void ToggleMainWindow()
    {
        if (Current is not App app)
            return;

        app.HandleInstanceCommand(app._mainWindow?.IsVisible == true ? DesktopInstance.Command.Hide : DesktopInstance.Command.Show);
    }

    public static void OpenSettings(string page = "home")
    {
        (Current as App)?._desktop?.OpenSettings(page);
    }

    internal static void EditWidget(WidgetConfig config)
    {
        if (Current is not App app || app._desktop == null) return;
        app._desktop.OpenSettings("widget-layout");
        app._desktop.Settings?.SelectWidget(config);
    }

    public static void OpenProfileEditor(int tabIndex = 0)
    {
        if (Current is not App app)
            return;

        if (app._profileEditor is { IsVisible: true } existing)
        {
            existing.SelectTab(tabIndex);
            existing.Activate();
            return;
        }

        app._profileEditor = new ProfileEditorWindow();
        app._profileEditor.Closed += (_, _) =>
        {
            app._profileEditor = null;
        };
        app._profileEditor.SelectTab(tabIndex);
        app._profileEditor.Show();
    }

    public static void OpenLoginWindow()
    {
        if (Current is not App app)
            return;

        if (app._loginWindow is { IsVisible: true } existing)
        {
            existing.Activate();
            return;
        }

        app._loginWindow = new LoginWindow();
        app._loginWindow.Closed += (_, _) =>
        {
            app._loginWindow = null;
        };
        app._loginWindow.Show();
    }

    private void DisposeDesktopServices()
    {
        StopClassroom();
        AppServices.Day.Dispose();
    }

    private void StopClassroom()
    {
        RemoveTray();
        _desktop?.Dispose();
        _desktop = null;
        _nexVoice?.Dispose();
        AppServices.NexVoice = _nexVoice = null;
        _runtime?.Dispose();
        _runtime = null;
    }

    public static void ExitApp()
    {
        Lifetime?.Shutdown();
    }

    
    
    
    
    public static void OpenWindowsSpeechSettings()
    {
        try
        {
            Process.Start(new ProcessStartInfo("ms-settings:privacy-speech") { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            Services.NexVoiceLog.Write("打开系统语音设置失败：" + ex.Message);
        }
    }

    
    public static void ShowOobePreview()
    {
        if (Current is not App app)
            return;

        if (app._oobePreview is { IsVisible: true } existing)
        {
            existing.Activate();
            return;
        }

        app._oobePreview = new Views.OobeWindow(OobeMode.SettingsPreview);
        app._oobePreview.Closed += (_, _) => app._oobePreview = null;
        app._oobePreview.Show();
        app._oobePreview.Activate();
    }

    public static void OpenNexChat()
    {
        if (Current is not App app)
            return;

        if (app._nexChatWindow is { IsVisible: true } existing)
        {
            existing.Activate();
            return;
        }

        var window = new Views.NexChatWindow();
        app._nexChatWindow = window;
        window.Closed += (_, _) =>
        {
            if (ReferenceEquals(app._nexChatWindow, window))
                app._nexChatWindow = null;
        };
        PositionNexChatWindow(window, app._mainWindow);
        window.Show();
        window.Activate();
    }

    private static void PositionNexChatWindow(NexChatWindow window, MainWindow? mainWindow)
    {
        if (mainWindow?.Screens.Primary is not { } screen)
            return;

        var scale = screen.Scaling > 0 ? screen.Scaling : 1;
        var top = mainWindow.GetIslandScreenRect()?.Bottom ?? screen.WorkingArea.Y + (int)(96 * scale);
        top += (int)(12 * scale);
        var availableHeight = Math.Max((int)(window.MinHeight * scale), screen.WorkingArea.Bottom - top - 8);
        var availableWidth = Math.Max((int)(window.MinWidth * scale), screen.WorkingArea.Width - 24);

        window.WindowStartupLocation = WindowStartupLocation.Manual;
        window.Width = Math.Min(window.Width, availableWidth / scale);
        window.Height = Math.Min(window.Height, availableHeight / scale);
        window.Position = new PixelPoint(
            screen.WorkingArea.X + (screen.WorkingArea.Width - (int)(window.Width * scale)) / 2,
            top);
    }

    
    public static void RestartApplication()
    {
        try { DesktopInstance.StartReplacement(); }
        catch (Exception ex) { LogCrash(ex); return; }
        ExitApp();
    }

    

    private TrayMenuWindow? _trayMenu;
    private WindowsTrayIcon? _trayIcon;

    private void InstallTray(Window owner, Func<PixelPoint?>? cursor = null, WindowsTrayIcon.RegisterIcon? register = null) =>
        _trayIcon ??= new WindowsTrayIcon(owner, ShowTrayMenu, cursor, register);

    private void RemoveTray()
    {
        _trayIcon?.Dispose();
        _trayIcon = null;
        _trayMenu?.Close();
        _trayMenu = null;
    }

    private void ShowTrayMenu(PixelRect? anchor, bool keyboard)
    {
        EnsureTrayMenu();
        _trayMenu?.OpenAt(anchor, keyboard);
    }

    private void EnsureTrayMenu()
    {
        if (_trayMenu is not null)
            return;

        var menu = new Views.TrayMenuWindow();
        Views.TrayMenuWindow.Item[] actions = _mainWindow is null ?
        [
            new("\uE154", "继续首次设置", () =>
            {
                if (_oobeWindow is not { } setup) return;
                if (setup.WindowState == WindowState.Minimized) setup.WindowState = WindowState.Normal;
                if (!setup.IsVisible) setup.Show();
                setup.Activate();
            }),
            new("\uE140", "退出", ExitApp)
        ] :
        [
            new Views.TrayMenuWindow.Item("\uE0BA", "显示 / 隐藏主界面", ToggleMainWindow),
            new Views.TrayMenuWindow.Item("\uE1F0", "清除通知", () => _runtime?.Notifications.CancelAll())
            {
                VisibleWhen = () => _runtime?.Notifications.HasNotifications == true
            },
            Views.TrayMenuWindow.Separator,
            new Views.TrayMenuWindow.Item("\uE1F9", "编辑档案…", () => OpenProfileEditor(0)),
            new Views.TrayMenuWindow.Item("\uE19E", "加载课表…", () => _ = LoadTimetableFromMenuAsync()),
            new Views.TrayMenuWindow.Item("\uE24A", "换课…", () => OpenProfileEditor(3)),
            Views.TrayMenuWindow.Separator,
            new Views.TrayMenuWindow.Item("\uE12C", "编辑主界面…", () =>
            {
                if (_mainWindow is not { } overlay) return;
                if (!overlay.IsVisible) ToggleMainWindow();
                overlay.EnterEditMode();
            }),
            new Views.TrayMenuWindow.Item("\uE154", "应用设置…", () => OpenSettings()),
            Views.TrayMenuWindow.Separator,
            new Views.TrayMenuWindow.Item("\uE412", "NEX Intelligence与 Copilot…", OpenNexChat,
                "avares://ClassNex/Assets/Fonts/#lucide"),
            Views.TrayMenuWindow.Separator,
            new Views.TrayMenuWindow.Item("\uE145", "重启 ClassNEX", RestartApplication),
            new Views.TrayMenuWindow.Item("\uE140", "退出", ExitApp),
        ];
        menu.Build(actions);
        menu.KeyboardDismissed += (_, _) => _trayIcon?.RestoreKeyboardFocus();

        menu.Closed += (_, _) =>
        {
            if (ReferenceEquals(_trayMenu, menu))
                _trayMenu = null;
        };

        _trayMenu = menu;
        menu.Prewarm();
    }

    


    
    private async Task LoadTimetableFromMenuAsync()
    {
        var owner = _mainWindow ?? Lifetime?.MainWindow;
        if (owner is null)
            return;

        var path = await Services.FilePickerHelper.PickTimetableAsync(owner);
        if (path is null)
            return;

        Services.AppServices.LoadTimetable(path);
    }
}
