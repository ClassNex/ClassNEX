using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Xaml.Interactions.DragAndDrop;
using ClassNex.Services;

namespace ClassNex.Views;

public partial class WidgetCanvasWindow
{
    private sealed record DragPress(IPointer Pointer, Control Source, object Payload, Point Start, Point Offset, DragDropEffects Effect);
    private DragPress? _press;
    private bool _dragging, _commitDrag;

    internal bool ArmDrag(Control source, object payload, PointerPressedEventArgs e)
    {
        if (_press != null || ManagedDragDropService.Instance.IsDragging || !e.GetCurrentPoint(source).Properties.IsLeftButtonPressed ||
            e.KeyModifiers.HasFlag(KeyModifiers.Alt)) return false;
        var copy = payload is WidgetTypeInfo || payload is CanvasItem { Component: not null } && e.KeyModifiers.HasFlag(KeyModifiers.Control);
        var origin = e.GetPosition(this);
        var offset = source.TranslatePoint(default, this)!.Value - origin;
        source.Focus();
        e.Pointer.Capture(source);
        if (e.Pointer.Captured != source) return false;
        _press = new(e.Pointer, source, payload, origin, new Point(offset.X, offset.Y), copy ? DragDropEffects.Copy : DragDropEffects.Move);
        source.PointerCaptureLost += LostDrag;
        e.Handled = true;
        return true;
    }

    private void LostDrag(object? sender, PointerCaptureLostEventArgs e)
    {
        if (e.Pointer == _press?.Pointer) FinishDrag(false);
    }

    private void MoveDrag(object? sender, PointerEventArgs e)
    {
        if (_press is not { } press || e.Pointer != press.Pointer) return;
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) { FinishDrag(false); return; }
        var point = e.GetPosition(this);
        var service = ManagedDragDropService.Instance;
        if (!_dragging)
        {
            var delta = point - press.Start;
            if (Math.Abs(delta.Y) <= 3 && (press.Payload is CanvasItem { Component: null } || Math.Abs(delta.X) <= 3)) return;
            // A separate preview HWND can release capture while the first move is still being dispatched.
            var size = press.Source.Bounds.Size;
            var scale = press.Payload is CanvasItem ? _sceneScale.ScaleX : 1;
            DragImage.Width = size.Width * scale;
            DragImage.Height = size.Height * scale;
            DragImage.Background = new VisualBrush(press.Source) { Stretch = Stretch.Fill };
            DragImage.Opacity = press.Payload is WidgetTypeInfo ? .65 : .5;
            DragImage.IsVisible = true;
            _dragging = true;
            service.Begin(this, press.Payload, "Context", press.Effect, point);
        }
        Canvas.SetLeft(DragImage, point.X + press.Offset.X);
        Canvas.SetTop(DragImage, point.Y + press.Offset.Y);
        service.Move(point);
        e.Handled = true;
    }

    private void ReleaseDrag(object? sender, PointerReleasedEventArgs e)
    {
        if (e.Pointer != _press?.Pointer || e.InitialPressMouseButton != MouseButton.Left) return;
        e.Handled = _dragging;
        if (_dragging) ManagedDragDropService.Instance.Move(e.GetPosition(this));
        FinishDrag(true);
    }

    private void FinishDrag(bool commit)
    {
        if (_press is not { } press) return;
        _press = null;
        press.Source.PointerCaptureLost -= LostDrag;
        if (press.Pointer.Captured == press.Source) press.Pointer.Capture(null);
        if (!_dragging) return;
        _dragging = false;
        // End dispatches Drop even after capture loss. Only a matching release may write the layout.
        _commitDrag = commit;
        try { ManagedDragDropService.Instance.End(); }
        finally { _commitDrag = false; DragImage.IsVisible = false; DragImage.Background = null; }
    }
}
