using System.Numerics;
using ClassNex.Models;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Hosting;
using Microsoft.UI.Xaml.Input;
using Windows.Foundation;
using Windows.System;

namespace ClassNex.WinUI;

public sealed partial class NativeSettingsWindow
{
    private sealed record WidgetPayload(string? Type = null, WidgetConfig? Item = null, int? Row = null);

    private sealed class WidgetDrag
    {
        private readonly Grid _page;
        private readonly ScrollViewer _viewport;
        private readonly Canvas _preview = new() { IsHitTestVisible = false, Opacity = .65 };
        private readonly List<(FrameworkElement Surface, Action<WidgetPayload, Point, bool> Over, Action Leave, bool InViewport)> _targets = [];
        private FrameworkElement? _source;
        private Pointer? _pointer;
        private WidgetPayload? _payload;
        private Point _start, _anchor;
        private bool _active, _transferring;
        private Action? _leave;

        public WidgetDrag(Grid page, ScrollViewer viewport)
        {
            _page = page;
            _viewport = viewport;
            Grid.SetRowSpan(_preview, 2);
            Canvas.SetZIndex(_preview, 100);
            page.Children.Add(_preview);
            page.AddHandler(UIElement.PointerMovedEvent, new PointerEventHandler(Move), true);
            page.AddHandler(UIElement.PointerReleasedEvent, new PointerEventHandler(Release), true);
            page.AddHandler(UIElement.PointerCaptureLostEvent, new PointerEventHandler(Cancel), true);
            page.AddHandler(UIElement.PointerCanceledEvent, new PointerEventHandler(Cancel), true);
            page.Unloaded += (_, _) => Clear();
            page.PreviewKeyDown += (_, e) =>
            {
                if (_active && e.Key == VirtualKey.Escape) { Clear(); e.Handled = true; }
            };
        }

        public void Source(FrameworkElement source, WidgetPayload data, Action? select = null)
        {
            source.ManipulationMode = ManipulationModes.None;
            AutomationProperties.SetHelpText(source, data.Row != null ? "上下拖动调整行顺序" : "拖动到目标位置，按 Esc 取消");
            source.AddHandler(UIElement.PointerPressedEvent, new PointerEventHandler((_, e) =>
            {
                var point = e.GetCurrentPoint(_page);
                if (_pointer != null || !point.Properties.IsLeftButtonPressed) return;
                _pointer = e.Pointer;
                _start = point.Position;
                _anchor = e.GetCurrentPoint(source).Position;
                _source = source;
                _payload = data;
                select?.Invoke();
            }), true);
        }

        public void Target(FrameworkElement surface, Action<WidgetPayload, Point, bool> over, Action leave, bool inViewport = true)
        {
            AutomationProperties.SetHelpText(surface, "拖到此处插入组件");
            _targets.Add((surface, over, leave, inViewport));
        }

        private void Move(object sender, PointerRoutedEventArgs e)
        {
            if (_pointer?.PointerId != e.Pointer.PointerId || _source == null || _payload == null) return;
            var point = e.GetCurrentPoint(_page);
            if (!point.Properties.IsLeftButtonPressed || !_source.IsLoaded) { Clear(); return; }
            var at = point.Position;
            if (!_active)
            {
                if (Math.Abs(at.Y - _start.Y) <= 3 && (_payload.Row != null || Math.Abs(at.X - _start.X) <= 3)) return;
                // Buttons capture the press. Transfer it before release so a move cannot also fire Click.
                _transferring = true;
                try
                {
                    _source.ReleasePointerCapture(e.Pointer);
                    _active = _page.CapturePointer(e.Pointer);
                }
                finally { _transferring = false; }
                if (!_active) { Clear(); return; }
                var visual = ElementCompositionPreview.GetElementVisual(_source);
                var compositor = visual.Compositor;
                var surface = compositor.CreateVisualSurface();
                surface.SourceVisual = visual;
                surface.SourceSize = new Vector2((float)_source.ActualWidth, (float)_source.ActualHeight);
                var shadow = compositor.CreateSpriteVisual();
                shadow.Size = surface.SourceSize;
                shadow.Brush = compositor.CreateSurfaceBrush(surface);
                ElementCompositionPreview.SetElementChildVisual(_preview, shadow);
            }
            e.Handled = true;
            _preview.Translation = new Vector3((float)(at.X - _anchor.X), (float)(at.Y - _anchor.Y), 0);
            Route(_payload, at, false);
        }

        private void Route(WidgetPayload data, Point at, bool drop)
        {
            var visible = new Rect(0, 0, _viewport.ActualWidth, _viewport.ActualHeight)
                .Contains(_page.TransformToVisual(_viewport).TransformPoint(at));
            foreach (var (surface, over, leave, inViewport) in _targets)
            {
                if (!surface.IsLoaded || inViewport && !visible) continue;
                var point = _page.TransformToVisual(surface).TransformPoint(at);
                if (!new Rect(0, 0, surface.ActualWidth, surface.ActualHeight).Contains(point)) continue;
                if (_leave != leave) _leave?.Invoke();
                if (!drop) _leave = leave;
                over(data, point, drop);
                return;
            }
            _leave?.Invoke(); _leave = null;
        }

        private void Release(object sender, PointerRoutedEventArgs e)
        {
            if (_pointer?.PointerId != e.Pointer.PointerId) return;
            var data = _active ? _payload : null;
            var at = e.GetCurrentPoint(_page).Position;
            Clear();
            if (data == null) return;
            e.Handled = true;
            Route(data, at, true);
        }

        private void Cancel(object sender, PointerRoutedEventArgs e)
        {
            if (!_transferring && _pointer?.PointerId == e.Pointer.PointerId) Clear();
        }

        private void Clear()
        {
            var pointer = _pointer;
            _pointer = null; _payload = null; _source = null;
            if (!_active || pointer == null) return;
            _active = false;
            _leave?.Invoke(); _leave = null;
            ElementCompositionPreview.SetElementChildVisual(_preview, null);
            _page.ReleasePointerCapture(pointer);
        }
    }
}
