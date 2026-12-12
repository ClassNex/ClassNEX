using Avalonia;
using Avalonia.Animation;
using Avalonia.Animation.Easings;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Styling;
using ClassNex.Models;
using ClassNex.Services;
using ClassNex.Styles;

namespace ClassNex.Widgets;

internal sealed class ContainerWidget : WidgetBase
{
    private sealed record Slot(WidgetBase Widget, Border Host);
    private static readonly WidgetPlayback Defaults = new();
    private readonly List<Slot> _slots = [];
    private readonly List<int> _eligible = [];
    private readonly Queue<int> _shuffle = new();
    private readonly int _depth;
    private readonly Panel _panel;
    private readonly TransitioningContentControl? _carousel;
    private readonly WidgetScrollViewport? _scroll;
    private int _selected = -1, _direction = 1;
    private DateTime _lastTick;
    private readonly static IPageTransition Slide = new SlideTransition();
    public override string Type { get; }

    public ContainerWidget(string type, int depth)
    {
        Type = type; _depth = depth;
        _panel = type == "stack" ? new Panel() : new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12 };
        if (type == "carousel")
            View = _carousel = new TransitioningContentControl { ClipToBounds = true, PageTransition = null, HorizontalContentAlignment = HorizontalAlignment.Stretch };
        else if (type == "scroll") View = _scroll = new WidgetScrollViewport { Child = _panel };
        else View = _panel;
        View.VerticalAlignment = VerticalAlignment.Center;
    }

    public override void Refresh(WidgetContext ctx)
    {
        var index = 0;
        var source = Config.Children;
        if (source != null && _depth < WidgetConfig.MaxDepth)
        {
            foreach (var child in source)
            {
                if (child == null || !child.IsEnabled || ReferenceEquals(child, Config) || WidgetRegistry.Find(child.Type) == null) continue;
                if (index == _slots.Count || !ReferenceEquals(_slots[index].Widget.Config, child) || _slots[index].Widget.Type != child.Type || _slots[index].Widget.TypographyChanged)
                {
                    RemoveFrom(index);
                    if (WidgetFactory.Build(child, _depth + 1) is not { } widget) continue;
                    widget.ApplyPresentation();
                    var host = new Border { Child = widget.DisplayView, VerticalAlignment = VerticalAlignment.Center };
                    _slots.Add(new(widget, host));
                    if (_carousel == null) _panel.Children.Add(host);
                }
                index++;
                if (index >= WidgetConfig.MaxNodes) break;
            }
        }
        RemoveFrom(index);
        _eligible.Clear();
        for (var i = 0; i < _slots.Count; i++)
        {
            var (widget, host) = _slots[i];
            var allowed = ctx.Allows(widget.Config);
            widget.SetClassroomVisibility(allowed);
            if (allowed) widget.Refresh(ctx);
            widget.ApplyPresentationIn(host);
            host.IsVisible = widget.View.IsVisible;
            if (host.IsVisible) _eligible.Add(i);
        }
        SetContentVisible(_eligible.Count != 0);
        var playback = Config.Playback ?? Defaults;
        _scroll?.Update(playback);
        if (_carousel == null) return;
        var previous = _selected;
        if (_eligible.Count == 0) _selected = -1;
        else if (!_eligible.Contains(_selected)) { _selected = _eligible[0]; _lastTick = ctx.Now; }
        else if (ctx.Now < _lastTick) _lastTick = ctx.Now;
        else if (_eligible.Count > 1 && (ctx.Now - _lastTick).TotalSeconds >= Safe(playback.SlideSeconds, 15, 1, 86400))
        {
            _lastTick = ctx.Now;
            var at = _eligible.IndexOf(_selected);
            if (playback.SlideMode == 1)
            {
                while (_shuffle.Count != 0 && (!_eligible.Contains(_shuffle.Peek()) || _shuffle.Peek() == _selected)) _shuffle.Dequeue();
                if (_shuffle.Count == 0)
                {
                    var order = _eligible.Where(x => x != _selected).ToArray(); Random.Shared.Shuffle(order);
                    foreach (var entry in order) _shuffle.Enqueue(entry);
                }
                _selected = _shuffle.Dequeue();
            }
            else if (playback.SlideMode == 2)
            {
                if (at + _direction < 0 || at + _direction >= _eligible.Count) _direction = -_direction;
                _selected = _eligible[at + _direction];
            }
            else _selected = _eligible[(at + 1) % _eligible.Count];
        }
        if (previous == _selected && (_selected < 0 || ReferenceEquals(_carousel.Content, _slots[_selected].Host))) return;
        _carousel.PageTransition = playback.SlideAnimation && DesktopMotion.IsEnabled && previous >= 0 && _selected >= 0 ? Slide : null;
        _carousel.Content = _selected >= 0 ? _slots[_selected].Host : null;
    }

    private void RemoveFrom(int index)
    {
        if (index >= _slots.Count) return;
        if (_selected >= index && _carousel != null) { _carousel.PageTransition = null; _carousel.Content = null; _selected = -1; }
        _shuffle.Clear();
        for (var i = _slots.Count - 1; i >= index; i--)
        {
            if (_carousel == null) _panel.Children.RemoveAt(i);
            _slots.RemoveAt(i);
        }
    }

    internal static double Safe(double value, double fallback, double low, double high) => double.IsFinite(value) ? Math.Clamp(value, low, high) : fallback;

    private sealed class SlideTransition : IPageTransition
    {
        public Task Start(Visual? from, Visual? to, bool forward, CancellationToken token) => Task.WhenAll(Play(from, false, token), Play(to, true, token));

        private static async Task Play(Visual? visual, bool entering, CancellationToken token)
        {
            if (visual == null || token.IsCancellationRequested) return;
            var position = new TranslateTransform(); visual.RenderTransform = position; visual.IsVisible = true;
            var distance = new Animation { Duration = TimeSpan.FromMilliseconds(250), Easing = Easing.Parse("0.65,0,0.35,1"), Children =
                { new KeyFrame { Cue = new Cue(0), Setters = { new Setter(TranslateTransform.YProperty, entering ? -40d : 0d) } },
                  new KeyFrame { Cue = new Cue(1), Setters = { new Setter(TranslateTransform.YProperty, entering ? 0d : 40d) } } } };
            var fade = new Animation { Duration = TimeSpan.FromMilliseconds(250), Children =
                { new KeyFrame { Cue = new Cue(0), Setters = { new Setter(Visual.OpacityProperty, entering ? 0d : 1d) } },
                  new KeyFrame { Cue = new Cue(1), Setters = { new Setter(Visual.OpacityProperty, entering ? 1d : 0d) } } } };
            try { await Task.WhenAll(distance.RunAsync(position, token), fade.RunAsync(visual, token)); }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { }
            finally
            {
                if (ReferenceEquals(visual.RenderTransform, position))
                {
                    visual.RenderTransform = null;
                    if (!token.IsCancellationRequested) visual.IsVisible = entering;
                }
            }
        }
    }
}
