using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using ClassNex.Models;
using ClassNex.Services;
using ClassNex.Styles;

namespace ClassNex.Widgets;


public sealed class ScheduleWidget : WidgetBase
{
    private readonly StackPanel _root;

    private TextBlock? _timeText;
    private Control? _countdownPill;
    private TextBlock? _pillText;
    private Border? _progressTrack;
    private Border? _progressFill;
    private string? _state;
    private List<CourseSlot>? _lastSlots;
    private (string Title, TimeSpan Start, TimeSpan End)? _current;
    private bool _currentIsBreak;
    private TodaySummary? _periodDay;
    private IReadOnlyList<TemporaryTimeItem>? _periodTemplate;
    private TimeSpan _periodFrom, _periodUntil;
    private CourseSlot? _next;
    private (DateTime Day, List<CourseSlot> Slots, string TomorrowParity, bool Mark, int Mode) _reference;
    private List<CourseSlot>? _tomorrow;
    private HashSet<TimeSpan>? _changes;
    private (bool Enabled, string? Text) _placeholder;
    private (double Font, double Spacing, bool Fade, int Width, bool OnlyCurrent, bool HideFinished, bool Details, int Seconds) _viewOptions;
    private TimeSpan _currentStart;
    private TimeSpan _currentEnd;

    public override string Type => "schedule";

    public double? CurrentProgress { get; private set; }

    public string DebugLayout()
    {
        var time = _timeText is null
            ? "time=(无)"
            : $"time={(_timeText.IsVisible ? "显示" : "隐藏")} {_timeText.Bounds.Width:0.0}x{_timeText.Bounds.Height:0.0}";
        var pill = _countdownPill is null
            ? "pill=(无)"
            : $"pill={(_countdownPill.IsVisible ? "显示" : "隐藏")} {_countdownPill.Bounds.Width:0.0}x{_countdownPill.Bounds.Height:0.0}" +
              $" text={_pillText?.Bounds.Width:0.0}x{_pillText?.Bounds.Height:0.0}";
        var bar = _progressTrack is null
            ? "bar=(无)"
            : $"bar={(_progressTrack.IsVisible ? "显示" : "隐藏")} {_progressTrack.Bounds.Width:0.0}x{_progressTrack.Bounds.Height:0.0}" +
              $" fill={_progressFill?.Width:0.0}";
        return $"{time} | {pill} | {bar} | progress={CurrentProgress:0.000}";
    }

    public ScheduleWidget()
    {
        _root = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            VerticalAlignment = VerticalAlignment.Center,
            Height = CiPalette.IslandHeight,
        };

        View = _root;
    }

    public override void Refresh(WidgetContext ctx)
    {
        var now = ctx.Now.TimeOfDay;
        var day = ctx.Today;

        if (ctx.Profile.Subjects.Count == 0 && !ctx.Profile.IsTimetableConfigured(DateOnly.FromDateTime(ctx.Now)))
        {
            ShowPlaceholder("import");
            return;
        }

        IReadOnlyList<TemporaryTimeItem> template = day.Current == null && !day.IsEmpty && !day.IndependentTimeLayout.HasValue
            ? ctx.Settings.TimeLayout.GetClassroomPeriods() : Array.Empty<TemporaryTimeItem>();
        var cur = _current;
        var isBreak = _currentIsBreak;
        if (_state != "day" || !ReferenceEquals(_periodDay, day) || !ReferenceEquals(_periodTemplate, template) || now < _periodFrom || now >= _periodUntil)
        {
            var period = WidgetClassroomPeriod.At(day, now, template, out cur);
            isBreak = period.Kind is ClassTimeKind.Break or ClassTimeKind.Action;
            _periodDay = day;
            _periodTemplate = template;
            _periodFrom = now;
            _periodUntil = period.Until;
        }
        var budget = double.IsFinite(ctx.ScheduleWidth) ? (int)Math.Max(100, Math.Floor(ctx.ScheduleWidth / 4) * 4) : 560;
        var tomorrow = ctx.Now.Date.AddDays(1);
        var reference = (ctx.Now.Date, day.Slots, Config.TomorrowScheduleShowMode == 0 ? "" : AppServices.Time.GetCurrentParity(tomorrow),
            Config.HighlightChangedClass, Config.TomorrowScheduleShowMode);
        if (_reference != reference)
        {
            _reference = reference;
            _tomorrow = Config.TomorrowScheduleShowMode == 0 ? null : AppServices.Time.GetTodaySlots(ctx.Profile, tomorrow);
            _changes = null;
            if (Config.HighlightChangedClass && ctx.Profile.TemporarySchedules.ContainsKey(DateOnly.FromDateTime(ctx.Now)))
            {
                var original = AppServices.Time.GetDaySlots(ctx.Profile, day.DayNumber, day.Parity);
                _changes = day.Slots.Where(slot => original.Any(b => b.Start == slot.Start && b.End == slot.End && b.Subject != slot.Subject))
                    .Select(slot => slot.Start).ToHashSet();
            }
            _state = null;
        }
        var noDisplay = cur == null && (day.IsEmpty || day.IsFinished && Config.HideFinishedClass);
        var showTomorrow = Config.TomorrowScheduleShowMode switch
        {
            1 => day.IsFinished && cur == null, 2 => true, 3 => noDisplay, _ => false
        };
        if (showTomorrow && _tomorrow is { Count: > 0 } nextDay)
        {
            if (_state == "tomorrow" && _viewOptions.Font == Config.FontScale && _viewOptions.Spacing == Config.ScheduleSpacing && _viewOptions.Width == budget) return;
            _state = "tomorrow"; _viewOptions.Font = Config.FontScale; _viewOptions.Spacing = Config.ScheduleSpacing; _viewOptions.Width = budget;
            ClearCurrent(); CurrentProgress = null; _root.Children.Clear();
            _root.Children.Add(Pill(Text("明天", Size(CiSecondary), CiPalette.WidgetAccentBrush()), padding: 7, margin: new Thickness(0, 0, WidgetGap, 0)));
            foreach (var slot in nextDay) _root.Children.Add(BuildMinimized(slot, false));
            FitToViewport(nextDay, null, budget);
            return;
        }
        if (noDisplay || Config.TomorrowScheduleShowMode == 2)
        {
            ShowPlaceholder(day.IsFinished && Config.TomorrowScheduleShowMode != 2 ? "finished" : "empty");
            return;
        }

        var slots = day.Slots;
        var options = (Config.FontScale, Config.ScheduleSpacing, Config.FadeCompletedClasses, budget,
            Config.ShowCurrentLessonOnlyOnClass, Config.HideFinishedClass, Config.ShowTimeDetails, Config.CountdownSeconds);
        if (_state == "day" && _current == cur && _currentIsBreak == isBreak && _next == day.Next && options == _viewOptions &&
            (_lastSlots == slots || _lastSlots is not null && slots.SequenceEqual(_lastSlots)))
        {
            if (cur is not null)
                UpdateCurrentLive(now);
            return;
        }

        _state = "day";
        _current = cur;
        _currentIsBreak = isBreak;
        _next = day.Next;
        _lastSlots = slots;
        _viewOptions = options;
        ClearCurrent();

        _currentStart = cur?.Start ?? default;
        _currentEnd = cur?.End ?? default;
        CurrentProgress = cur is null ? null : ProgressFraction(cur.Value.Start, cur.Value.End, now);

        _root.Children.Clear();

#if DEBUG
        if (Environment.GetEnvironmentVariable("CLASSNEX_VERIFY") == "1")
        {
            var probe = Text("早", Size(CiEmphasized), White());
            probe.Measure(Avalonia.Size.Infinity);
            System.IO.File.AppendAllText(
                System.IO.Path.Combine(AppContext.BaseDirectory, "_verify.log"),
                $"ScheduleWidget 科目字号 = {Size(CiEmphasized):0.00} 逻辑（CI Emphasized {CiEmphasized}，整体 ×缩放）；" +
                $"「早」实测 = 宽 {probe.DesiredSize.Width:0.0} × 高 {probe.DesiredSize.Height:0.0} 逻辑\n");
        }
#endif

        var showInterlude = isBreak;
        foreach (var slot in slots)
        {
            if (showInterlude && slot.Start > now && cur is { } interlude)
            {
                AddExpanded(interlude.Title, interlude.Start, interlude.End, now, isBreak: true);
                showInterlude = false;
            }

            var isCurrent = slot.Contains(now);
            var isFinished = !isCurrent && slot.End <= now;

            if (isCurrent)
                AddExpanded(slot.Subject, slot.Start, slot.End, now);
            else if (!(isFinished && Config.HideFinishedClass) && !(Config.ShowCurrentLessonOnlyOnClass && ctx.Today.Current is not null))
                _root.Children.Add(BuildMinimized(slot, isFinished));
        }
        if (showInterlude && cur is { } finalInterlude)
            AddExpanded(finalInterlude.Title, finalInterlude.Start, finalInterlude.End, now, isBreak: true);
        FitToViewport(slots, day.Next, budget);
    }

    private void ShowPlaceholder(string state)
    {
        var placeholder = (Config.ShowPlaceholderOnEmptyClassPlan, state == "finished" ? Config.PlaceholderTextAllClassEnded : Config.PlaceholderTextNoClass);
        if (_state == state && _viewOptions.Font == Config.FontScale && _placeholder == placeholder) return;
        _placeholder = placeholder;
        _state = state;
        _lastSlots = null;
        _viewOptions.Font = Config.FontScale;
        ClearCurrent();
        CurrentProgress = null;
        _root.Children.Clear();
        if (state == "import") _root.Children.Add(BuildImportHint());
        else if (_placeholder.Enabled && !string.IsNullOrEmpty(_placeholder.Text)) _root.Children.Add(BuildEmptyHint());
    }

    private void FitToViewport(IReadOnlyList<CourseSlot> slots, CourseSlot? next, double available)
    {
        foreach (var item in _root.Children) item.Measure(Avalonia.Size.Infinity);
        var width = _root.Children.Sum(c => c.DesiredSize.Width);
        if (width <= available) return;

        var more = new Button { Content = "…", Padding = new Thickness(5, 0), MinWidth = 24, Height = 25, VerticalAlignment = VerticalAlignment.Center };
        ToolTip.SetTip(more, _state == "tomorrow" ? "查看明天的全部课程" : "查看今天的全部课程");
        var flyout = new MenuFlyout();
        foreach (var slot in slots)
        {
            var item = new MenuItem { Header = $"{slot.TimeRange}   {slot.Subject}" };
            item.Click += (_, _) => App.OpenProfileEditor(0);
            flyout.Items.Add(item);
        }
        more.Flyout = flyout;
        more.Measure(Avalonia.Size.Infinity);
        width += more.DesiredSize.Width;
        var focus = _root.Children.ToList().FindIndex(c => c.Tag is null);
        if (focus < 0) focus = next is null ? Math.Max(0, _root.Children.Count - 1) : _root.Children.ToList().FindIndex(c => Equals(c.Tag, next));
        var toCull = _root.Children.Select((control, i) => (control, distance: Math.Abs(i - focus)))
            .Where(x => x.control.Tag is CourseSlot).OrderBy(x => Equals(x.control.Tag, next)).ThenByDescending(x => x.distance).ToArray();
        foreach (var (control, _) in toCull)
        {
            if (width <= available) break;
            _root.Children.Remove(control);
            width -= control.DesiredSize.Width;
        }
        _root.Children.Add(more);
    }

    private Control BuildImportHint()
    {
        var content = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            VerticalAlignment = VerticalAlignment.Center,
            Spacing = 6,
            Children =
            {
                Text("尚未导入课程", Size(13.5), White(0.74)),
                Text("前往导入 ›", Size(13.5), CiPalette.WidgetAccentBrush()),
            },
        };

        var pill = Pill(content, padding: 12, margin: new Thickness(0, 0, WidgetGap, 0));
        pill.Name = "OverlayImportHint";
        pill.Cursor = new Cursor(StandardCursorType.Hand);

        return pill;
    }

    private Control BuildEmptyHint()
    {
        var pill = Pill(
            Text(_placeholder.Text ?? "", Size(13.5), White(0.55)),
            padding: 12,
            margin: new Thickness(0, 0, WidgetGap, 0));

        return pill;
    }

    private void ClearCurrent()
    {
        _timeText = null;
        _countdownPill = null;
        _pillText = null;
        _progressTrack = null;
        _progressFill = null;
    }

    private static TimeSpan LeftOf(TimeSpan end, TimeSpan now)
    {
#if DEBUG
        if (Environment.GetEnvironmentVariable("CLASSNEX_VERIFY_PILL") == "1")
            return TimeSpan.FromSeconds(45);
#endif
        return end - now;
    }

    private void AddExpanded(string title, TimeSpan start, TimeSpan end, TimeSpan now, bool isBreak = false)
    {
        var (control, time, pill, pillText, track, fill) = BuildExpandedItem(title, start, end, now, isBreak);
        _timeText = time;
        _countdownPill = pill;
        _pillText = pillText;
        _progressTrack = track;
        _progressFill = fill;
        CurrentProgress = ProgressFraction(start, end, now);
        UpdateProgressFill();
        track.SizeChanged += (_, _) => UpdateProgressFill();
        _root.Children.Add(control);
    }

    private void UpdateCurrentLive(TimeSpan now)
    {
        CurrentProgress = ProgressFraction(_currentStart, _currentEnd, now);
        UpdateProgressFill();

        var left = LeftOf(_currentEnd, now);
        var showPill = ShowCountdown(left);

        if (_timeText is not null)
        {
            _timeText.IsVisible = Config.ShowTimeDetails && !showPill;
            if (_timeText.IsVisible) _timeText.Text = Detail(_currentStart, _currentEnd, left);
        }

        if (_countdownPill is not null && _pillText is not null)
        {
            _countdownPill.IsVisible = showPill;
            if (showPill) _pillText.Text = Countdown(left);
        }
    }

    private void UpdateProgressFill()
    {
        if (_progressTrack is null || _progressFill is null || CurrentProgress is not { } progress)
            return;

        var width = _progressTrack.Bounds.Width;
        if (width <= 0)
            return;

        _progressFill.Width = Math.Max(0, width * progress);
    }

    private Control BuildMinimized(CourseSlot slot, bool isFinished)
    {
        var text = Text(
            slot.DisplayName,
            Size(14.5),
            _state == "day" && _changes?.Contains(slot.Start) == true ? CiPalette.WidgetAccentBrush() : White(0.92),
            FontWeight.Medium);

        var spacing = Math.Clamp(Config.ScheduleSpacing, 0.5, 2.0);
        var pill = Pill(text, padding: 7, margin: new Thickness(0, 0, WidgetGap * spacing, 0));
        pill.Tag = slot;
        ToolTip.SetTip(pill, $"{slot.Subject}  {slot.TimeRange}");

        var faded = isFinished && Config.FadeCompletedClasses;
        pill.Opacity = faded ? 0.42 : 1.0;

        return pill;
    }

    private (Control Control, TextBlock TimeText, Control Pill, TextBlock PillText, Border Track, Border Fill)
        BuildExpandedItem(string title, TimeSpan start, TimeSpan end, TimeSpan now, bool isBreak)
    {
        var name = Text(title, Size(16.5), !isBreak && _changes?.Contains(start) == true ? CiPalette.WidgetAccentBrush() : White(), FontWeight.Bold);
        name.MaxWidth = Size(190);
        name.TextTrimming = TextTrimming.CharacterEllipsis;
        ToolTip.SetTip(name, title);
        name.VerticalAlignment = VerticalAlignment.Center;

        var left = LeftOf(end, now);
        var remaining = Detail(start, end, left);

        var time = Text(remaining, Size(CiSecondary), White());
        time.VerticalAlignment = VerticalAlignment.Center;
        time.TextAlignment = TextAlignment.Right;
        time.MinWidth = 46;
        time.Margin = new Thickness(4, 0, 0, 0);

        var (pill, pillText) = BuildCountdownPill(Countdown(left));
        pill.Margin = new Thickness(8, 0, 0, 0);

        var showPill = ShowCountdown(left);
        time.IsVisible = Config.ShowTimeDetails && !showPill;
        pill.IsVisible = showPill;

        var row = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("*,Auto"),
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(12, 0, 12, 0),
            Children = { name, time, pill },
        };
        Grid.SetColumn(name, 0);
        Grid.SetColumn(time, 1);
        Grid.SetColumn(pill, 1);

        var track = new Border
        {
            Height = 2,
            CornerRadius = new CornerRadius(1),
            Background = CiPalette.WidgetAccentTint(0.16),
        };

        var fill = new Border
        {
            Height = 2,
            CornerRadius = new CornerRadius(1),
            Background = CiPalette.WidgetAccentBrush(),
            HorizontalAlignment = HorizontalAlignment.Left,
            Width = 0,
        };

        var progressHost = new Grid
        {
            Height = 2,
            Margin = new Thickness(12, 0, 12, 3),
            VerticalAlignment = VerticalAlignment.Bottom,
            Children = { track, fill },
        };

        var layout = new Grid
        {
            RowDefinitions = new RowDefinitions("*,5"),
            Children = { row, progressHost },
        };
        Grid.SetRow(row, 0);
        Grid.SetRow(progressHost, 1);

        var mask = new Border
        {
            Background = CiPalette.WidgetAccentTint(isBreak ? 0.12 : 0.18),
            BorderBrush = CiPalette.WidgetAccentTint(isBreak ? 0.30 : 0.46),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(10),
            Height = 36,
            VerticalAlignment = VerticalAlignment.Center,
            ClipToBounds = true,
            Margin = new Thickness(0, 0, WidgetGap, 0),
            Child = layout,
        };

        return (mask, time, pill, pillText, track, fill);
    }

    private (Control Pill, TextBlock Text) BuildCountdownPill(string text)
    {
        var pillText = Text(text, CiBody - 5, CiPalette.OnAccentBrush());
        pillText.VerticalAlignment = VerticalAlignment.Center;

        var pill = new Border
        {
            Background = CiPalette.WidgetAccentBrush(),
            CornerRadius = new CornerRadius(10),
            Padding = new Thickness(8, 1),
            Height = 20,
            VerticalAlignment = VerticalAlignment.Center,
            Child = pillText,
        };

        return (pill, pillText);
    }

    private static double ProgressFraction(TimeSpan start, TimeSpan end, TimeSpan now)
    {
        var total = end - start;
        if (total <= TimeSpan.Zero)
            return 0;

        var elapsed = now - start;
        return Math.Clamp(elapsed.TotalSeconds / total.TotalSeconds, 0, 1);
    }

    private bool ShowCountdown(TimeSpan left) => (Config.IsCountdownEnabled ?? Config.ShowTimeDetails) && Config.CountdownSeconds > 0 &&
        left >= TimeSpan.Zero && left.TotalSeconds <= Config.CountdownSeconds;

    private string Countdown(TimeSpan left) => Config.IsNonExactCountdownEnabled
        ? "<" + Minutes(Math.Ceiling(Config.CountdownSeconds / 60d), "min") : "-" + FormatClock(left);

    private static string Minutes(double value, string suffix = "m") => value >= 60
        ? $"{(int)value / 60}h{(int)value % 60:00}m" : $"{value:0}{suffix}";

    private string Detail(TimeSpan start, TimeSpan end, TimeSpan left)
    {
        var total = end - start;
        return Config.ExtraInfoType switch
        {
            0 => $"{start:hh\\:mm}-{end:hh\\:mm}",
            1 => $"{Minutes(Math.Floor((total - left).TotalMinutes))}/{Minutes(Math.Round(total.TotalMinutes))}",
            2 => $"-{Minutes(Math.Ceiling(left.TotalMinutes))}/{Minutes(Math.Round(total.TotalMinutes))}",
            3 when total > TimeSpan.Zero => $"{Math.Clamp(1 - left / total, 0, 1):P0}",
            4 when left.TotalSeconds > Config.ExtraInfo4ShowSecondsSeconds => "-" + Minutes(Math.Ceiling(left.TotalMinutes), "min"),
            _ => "-" + FormatClock(left)
        };
    }

    private static string FormatClock(TimeSpan left)
    {
        if (left < TimeSpan.Zero)
            left = TimeSpan.Zero;

        return left.TotalSeconds switch
        {
            >= 3600 => $"{(int)left.TotalHours}:{left.Minutes:00}:{left.Seconds:00}",
            _ => $"{(int)left.TotalMinutes}:{left.Seconds:00}",
        };
    }
}
