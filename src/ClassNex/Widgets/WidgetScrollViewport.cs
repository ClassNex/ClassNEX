using Avalonia;
using Avalonia.Animation.Easings;
using Avalonia.Controls;
using Avalonia.Rendering.Composition;
using Avalonia.Rendering.Composition.Animations;
using ClassNex.Models;
using ClassNex.Styles;

namespace ClassNex.Widgets;

internal sealed class WidgetScrollViewport : Decorator
{
    private WidgetPlayback _options = new();
    private (double Outer, double Inner, double Speed, double Pause, double Offset)? _running;
    private bool _attached;
    private static readonly LinearEasing Linear = new();

    public WidgetScrollViewport()
    {
        ClipToBounds = true;
        AttachedToVisualTree += (_, _) => { _attached = true; Changed(); };
        DetachedFromVisualTree += (_, _) => { _attached = false; Stop(); };
    }

    internal void Update(WidgetPlayback options) { _options = options; Changed(); }

    protected override Size MeasureOverride(Size availableSize)
    {
        if (Child == null) return default;
        Child.Measure(new Size(double.PositiveInfinity, availableSize.Height));
        return new(Math.Min(availableSize.Width, Child.DesiredSize.Width), Child.DesiredSize.Height);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        if (Child != null)
        {
            Child.Arrange(new Rect(0, 0, Math.Max(finalSize.Width, Child.DesiredSize.Width), finalSize.Height));
            Changed(finalSize.Width);
        }
        return finalSize;
    }

    private void Changed(double? viewport = null)
    {
        var width = viewport ?? Bounds.Width;
        var content = Child?.Bounds.Width ?? 0;
        if (!_attached || !IsEffectivelyVisible || !DesktopMotion.IsEnabled || width <= 0 || content <= width + .5) { Stop(); return; }
        var speed = ContainerWidget.Safe(_options.ScrollSpeed, 40, 1, 2000);
        var pause = ContainerWidget.Safe(_options.ScrollPause, 10, 0, 3600);
        var offset = pause > 0 ? ContainerWidget.Safe(_options.ScrollPauseOffset, 0, 0, content) : 0;
        var state = (width, content, speed, pause, offset);
        if (_running == state || Child == null || ElementComposition.GetElementVisual(Child) is not { } visual) return;
        _running = state;
        var exit = content / speed;
        var entry = width / speed;
        var cycle = pause + exit + entry;
        var key = (float)((pause + exit) / cycle);
        var anim = visual.Compositor.CreateVector3DKeyFrameAnimation();
        anim.Duration = TimeSpan.FromSeconds(cycle);
        anim.IterationBehavior = AnimationIterationBehavior.Forever;
        anim.InsertKeyFrame(0f, new Vector3D(-offset, 0, 0), Linear);
        if (pause > 0) anim.InsertKeyFrame((float)(pause / cycle), new Vector3D(-offset, 0, 0), Linear);
        anim.InsertKeyFrame(key, new Vector3D(-content, 0, 0), Linear);
        anim.InsertKeyFrame(Math.Min(.9999999f, MathF.BitIncrement(key)), new Vector3D(width, 0, 0), Linear);
        anim.InsertKeyFrame(1f, new Vector3D(-offset, 0, 0), Linear);
        visual.StartAnimation(nameof(visual.Offset), anim);
    }

    private void Stop()
    {
        if (_running == null) return;
        _running = null;
        if (Child != null && ElementComposition.GetElementVisual(Child) is { } visual)
        {
            visual.StopAnimation(nameof(visual.Offset));
            visual.Offset = new(0, 0, 0);
        }
    }
}
