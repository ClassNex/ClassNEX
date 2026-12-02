using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using ClassNex.Models;
using ClassNex.Styles;
using ClassNex.Widgets;

namespace ClassNex.Views;

public partial class WidgetCanvasWindow
{
    private sealed class CanvasDate : WidgetBase
    {
        private readonly TextBlock _date = new() { VerticalAlignment = VerticalAlignment.Center };
        public CanvasDate() => View = _date;
        public override string Type => "date";
        private (DateOnly Day, double Font, string? Ink, bool Custom)? _last;
        public override void Refresh(WidgetContext ctx)
        {
            var key = (DateOnly.FromDateTime(ctx.Now), Config.FontScale, Config.FontColor, Config.UseCustomFontColor);
            if (_last == key) return; _last = key;
            _date.Text = $"周{ "日一二三四五六"[(int)ctx.Now.DayOfWeek]} {ctx.Now:MM/dd}";
            _date.FontSize = Size(16); _date.Foreground = White();
        }
    }

    private sealed class CanvasSchedule : WidgetBase
    {
        private readonly StackPanel _slots = new() { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        public CanvasSchedule() => View = _slots;
        public override string Type => "schedule";
        private (List<CourseSlot> Slots, CourseSlot? Current, (string, TimeSpan, TimeSpan)? Period, double Font, double Spacing,
            bool Fade, bool Hide, bool Single, bool Details, string? Ink, bool Custom)? _shape;
        public override void Refresh(WidgetContext ctx)
        {
            var day = ctx.Today;
            var time = ctx.Now.TimeOfDay;
            WidgetClassroomPeriod.At(day, time, ctx.Settings.TimeLayout.GetClassroomPeriods(), out var current);
            var key = (day.Slots, day.Current, current, Config.FontScale, Config.ScheduleSpacing, Config.FadeCompletedClasses, Config.HideFinishedClass,
                Config.ShowCurrentLessonOnlyOnClass, Config.ShowTimeDetails, Config.FontColor, Config.UseCustomFontColor);
            if (_shape == key) return; _shape = key;
            _slots.Children.Clear();
            var spacing = Math.Clamp(double.IsFinite(Config.ScheduleSpacing) ? Config.ScheduleSpacing : 1, .25, 5);
            var currentAdded = false;
            void Active((string Title, TimeSpan Start, TimeSpan End) slot)
            {
                var text = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Spacing = 6,
                    Margin = new Thickness(12 * spacing, 0) };
                text.Children.Add(new TextBlock { Text = slot.Title, FontSize = Size(16), Foreground = White(), VerticalAlignment = VerticalAlignment.Center });
                if (Config.ShowTimeDetails) text.Children.Add(new TextBlock { Text = $"{slot.Start:hh\\:mm}–{slot.End:hh\\:mm}", FontSize = Size(14), Foreground = White(.84), VerticalAlignment = VerticalAlignment.Center });
                var track = new Border { Height = 2, VerticalAlignment = VerticalAlignment.Bottom, Background = White(.48) };
                _slots.Children.Add(new Border { MinHeight = 40, CornerRadius = new CornerRadius(4), Background = CiPalette.ChipSurfaceBrush(),
                    Child = new Grid { Children = { text, track } } }); currentAdded = true;
            }
            foreach (var lesson in day.Slots)
            {
                if (!currentAdded && current is { } active && active.Start <= lesson.Start) Active(active);
                if (lesson == day.Current || Config.ShowCurrentLessonOnlyOnClass && day.Current != null || Config.HideFinishedClass && lesson.End <= time) continue;
                _slots.Children.Add(new TextBlock { Text = lesson.DisplayName, FontSize = Size(16), Foreground = White(lesson.End <= time && Config.FadeCompletedClasses ? .55 : 1),
                    VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10 * spacing, 0) });
            }
            if (!currentAdded && current is { } remaining) Active(remaining);
            if (_slots.Children.Count == 0) _slots.Children.Add(new TextBlock { Text = day.IsFinished ? "今日课程已结束" : "今天没有课程", FontSize = Size(16), Foreground = White(.75) });
        }
    }
}
