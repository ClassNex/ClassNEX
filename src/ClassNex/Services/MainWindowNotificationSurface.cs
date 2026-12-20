using Avalonia.Threading;
using ClassNex.Controls.NotificationEffects;
using ClassNex.Core.Abstractions;
using ClassNex.Styles;
using ClassNex.Views;

namespace ClassNex.Services;

public sealed class MainWindowNotificationSurface : INotificationSurface
{
    private readonly TopmostEffectWindow _effectWindow;
    private readonly MainWindow _window;
    private readonly ReminderSound? _sound;
    private int _presentation;

    public MainWindowNotificationSurface(MainWindow window, TopmostEffectWindow effectWindow) : this(window, effectWindow, null) { }

    internal MainWindowNotificationSurface(MainWindow window, TopmostEffectWindow effectWindow, ReminderSound? sound)
    {
        _window = window;
        _sound = sound;
        _effectWindow = effectWindow;
    }

    private MainWindow? Window => _window.CanPresentReminder ? _window : null;

    public bool IsAvailable => _window.CanPresentReminder;

    private void PostForCurrent(Action show)
    {
        var presentation = Volatile.Read(ref _presentation);
        Dispatcher.UIThread.Post(() =>
        {
            if (presentation == Volatile.Read(ref _presentation)) show();
        });
    }

    public void ShowMask(string text, string leftGlyph, string rightGlyph, bool playEffect) =>
        ShowMask(text, leftGlyph, rightGlyph, playEffect, TimeSpan.Zero);

    public void ShowMask(string text, string leftGlyph, string rightGlyph, bool playEffect, TimeSpan lifetime)
    {
        PostForCurrent(() =>
        {
            var mainWindow = Window;
            if (mainWindow is null)
                return;

            if (playEffect && DesktopMotion.IsEnabled && mainWindow.GetIslandCenterOnScreen() is { } center && mainWindow.Screens.ScreenFromPoint(center) is { } screen)
            {
                _effectWindow.UpdateWindowPos(screen, 1 / screen.Scaling, WindowsOverlay.ForegroundCovers(screen.Bounds));
                _effectWindow.PlayEffect(new RippleEffect(center, mainWindow.ClassroomNotificationAccent));
            }

            mainWindow.ShowNotificationMask(text, leftGlyph, rightGlyph);
            _sound?.Play();
        });
    }

    public void ShowOverlay(
        string left,
        string subject,
        string teacher,
        string time,
        string prefix,
        string message,
        bool verticalPageTurn,
        TimeSpan trackDuration)
    {
        PostForCurrent(() => Window?.ShowNotificationOverlay(
            left,
            subject,
            teacher,
            time,
            prefix,
            message,
            verticalPageTurn,
            trackDuration));
    }

    public void ShowOverlay(string left, string subject, string teacher, string time, string prefix, string message,
        bool verticalPageTurn, TimeSpan trackDuration, INotificationOverlayProgress progress) =>
        ShowOverlay(new(left, subject, teacher, time, prefix, message, verticalPageTurn), null, trackDuration, progress);

    public void ShowOverlay(NotificationOverlay detail, int? seconds, TimeSpan trackDuration, INotificationOverlayProgress progress) =>
        PostForCurrent(() =>
        {
            if (Window is not { } window) return;
#if DEBUG
            window.ReviewOverlayDuration = trackDuration;
#endif
            window.ShowNotificationOverlay(detail, seconds, progress);
        });

    public void UpdateCountdown(int seconds) => PostForCurrent(() => Window?.UpdateNotificationOverlayCountdown(seconds));

    public void Hide()
    {
        Interlocked.Increment(ref _presentation);
        Dispatcher.UIThread.Post(() =>
        {
            _sound?.Stop();
            if (_effectWindow.ViewModel.EffectControls.Count > 0) _effectWindow.ViewModel.EffectControls.Clear();
            _window.HideNotificationMask();
        });
    }

    public void UpdateCountdown(string text)
    {
        PostForCurrent(() => Window?.UpdateNotificationOverlayCountdown(text));
    }
}
