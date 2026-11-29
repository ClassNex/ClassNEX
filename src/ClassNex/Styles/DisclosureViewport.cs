using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace ClassNex.Styles;

public sealed class DisclosureViewport : Decorator
{
    public static readonly StyledProperty<bool> IsExpandedProperty =
        AvaloniaProperty.Register<DisclosureViewport, bool>(nameof(IsExpanded));

    private double _fraction;
    private int _generation;

    public bool IsExpanded
    {
        get => GetValue(IsExpandedProperty);
        set => SetValue(IsExpandedProperty, value);
    }

    public DisclosureViewport()
    {
        ClipToBounds = true;
        IsVisible = false;
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        DesktopMotion.Changed += OnMotionChanged;
        Update(false);
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        DesktopMotion.Changed -= OnMotionChanged;
        ++_generation;
        base.OnDetachedFromVisualTree(e);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == IsExpandedProperty) Update(true);
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        if (Child is not { } body) return default;
        body.Measure(new Size(availableSize.Width, double.PositiveInfinity));
        return new Size(body.DesiredSize.Width, body.DesiredSize.Height * _fraction);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        if (Child is { } body) body.Arrange(new Rect(0, 0, finalSize.Width, body.DesiredSize.Height));
        return finalSize;
    }

    private void OnMotionChanged()
    {
        if (Dispatcher.UIThread.CheckAccess()) SettleIfReduced();
        else Dispatcher.UIThread.Post(SettleIfReduced);
    }

    private void SettleIfReduced()
    {
        if (this.IsAttachedToVisualTree() && !DesktopMotion.IsEnabled) Update(false);
    }

    private void Update(bool animate)
    {
        var generation = ++_generation;
        var open = IsExpanded;
        if (!open && IsKeyboardFocusWithin && TemplatedParent is Expander expander)
            expander.GetVisualDescendants().OfType<ToggleButton>()
                .FirstOrDefault(x => x.Name == "ExpanderHeader" && x.TemplatedParent == expander)?.Focus(NavigationMethod.Tab);
        KeyboardNavigation.SetTabNavigation(this, open ? KeyboardNavigationMode.Continue : KeyboardNavigationMode.None);
        IsHitTestVisible = open;
        var from = _fraction;
        var to = open ? 1d : 0d;
        var top = TopLevel.GetTopLevel(this);
        if (!animate || !DesktopMotion.IsEnabled || top is null || this.GetVisualParent() is not { IsEffectivelyVisible: true } || from == to)
        {
            SetFraction(to);
            return;
        }

        IsVisible = true;
        if (TemplatedParent is Expander { Bounds.Width: > 0 } owner)
            Child?.Measure(new Size(owner.Bounds.Width, double.PositiveInfinity));
        var naturalHeight = Child?.DesiredSize.Height ?? 0;
        var duration = Math.Max(65, Math.Clamp(160 + naturalHeight / 9, 160, 240) * Math.Sqrt(Math.Abs(to - from)));
        var start = Stopwatch.GetTimestamp();
        void Frame(TimeSpan _)
        {
            if (generation != _generation) return;
            var t = Math.Min(1, Stopwatch.GetElapsedTime(start).TotalMilliseconds / duration);
            SetFraction(t == 1 ? to : from + (to - from) * (1 - Math.Cos(Math.PI * t)) / 2);
            if (t < 1) top.RequestAnimationFrame(Frame);
        }
        top.RequestAnimationFrame(Frame);
    }

    private void SetFraction(double value)
    {
        _fraction = value;
        IsVisible = value > 0 || IsExpanded;
        InvalidateMeasure();
    }
}
