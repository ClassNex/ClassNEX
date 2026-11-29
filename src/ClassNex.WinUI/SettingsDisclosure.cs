using System.Diagnostics;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Markup;
using Microsoft.UI.Xaml.Media;

namespace ClassNex.WinUI;

public sealed partial class NativeSettingsWindow
{
    private ControlTemplate? _disclosureTemplate;
    private event Action? FinishDisclosureMotion;

    private Expander Disclosure(FrameworkElement header, FrameworkElement content, double? headerHeight = null)
    {
        _disclosureTemplate ??= (ControlTemplate)XamlReader.Load("""
            <ControlTemplate xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
                             xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" TargetType="Expander">
                <Grid>
                    <Grid.RowDefinitions><RowDefinition Height="Auto"/><RowDefinition Height="Auto"/></Grid.RowDefinitions>
                    <ToggleButton x:Name="ExpanderHeader" AutomationProperties.AutomationId="ExpanderToggleButton"
                        Style="{StaticResource ExpanderHeaderDownStyle}" Background="{ThemeResource ExpanderHeaderBackground}"
                        BorderThickness="{ThemeResource ExpanderHeaderBorderThickness}" MinHeight="{TemplateBinding MinHeight}"
                        HorizontalAlignment="Stretch" HorizontalContentAlignment="Stretch" VerticalContentAlignment="Center"
                        Content="{TemplateBinding Header}" IsChecked="{Binding IsExpanded, Mode=TwoWay, RelativeSource={RelativeSource TemplatedParent}}"/>
                    <Border x:Name="ExpanderContentClip" Grid.Row="1" Visibility="Collapsed">
                        <StackPanel>
                            <Border x:Name="ExpanderContent" Padding="{TemplateBinding Padding}" Background="{TemplateBinding Background}"
                                    BorderBrush="{TemplateBinding BorderBrush}" BorderThickness="{TemplateBinding BorderThickness}">
                                <ContentPresenter Content="{TemplateBinding Content}" HorizontalContentAlignment="Stretch"/>
                            </Border>
                        </StackPanel>
                    </Border>
                </Grid>
            </ControlTemplate>
            """);
        var row = new Expander { Header = header, Content = content, Template = _disclosureTemplate,
            HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Stretch };
        if (headerHeight is { } height) row.MinHeight = height;

        Border? viewport = null, body = null;
        ToggleButton? toggle = null;
        bool waitingForLayout = false, animating = false;
        double start = 0, target = 0, elapsed = 0, duration = 0;
        long lastFrame = 0;

        void Stop()
        {
            FinishDisclosureMotion -= Settle;
            if (waitingForLayout) { row.LayoutUpdated -= FirstLayout; waitingForLayout = false; }
            if (animating) { CompositionTarget.Rendering -= Frame; animating = false; }
        }

        void HeaderCorners(bool joined)
        {
            var radius = row.CornerRadius;
            toggle!.CornerRadius = joined ? new CornerRadius(radius.TopLeft, radius.TopRight, 0, 0) : radius;
        }

        void Settle()
        {
            Stop();
            if (viewport is null) return;
            viewport.Visibility = row.IsExpanded ? Visibility.Visible : Visibility.Collapsed;
            viewport.IsHitTestVisible = row.IsExpanded;
            viewport.ClearValue(FrameworkElement.HeightProperty);
            HeaderCorners(row.IsExpanded);
        }

        void Frame(object? sender, object args)
        {
            if (!animating || viewport is null) return;
            var now = Stopwatch.GetTimestamp();
            // A cold editor can take a frame to create its text controls; do not skip most of the reveal on that frame.
            if (lastFrame != 0) elapsed += Math.Min(32, Stopwatch.GetElapsedTime(lastFrame, now).TotalMilliseconds);
            lastFrame = now;
            if (elapsed >= duration) { Settle(); return; }
            var progress = (1 - Math.Cos(Math.PI * elapsed / duration)) / 2;
            viewport.Height = start + (target - start) * progress;
        }

        void Animate(double from, double fullHeight, bool open)
        {
            start = from;
            target = open ? fullHeight : 0;
            var distance = Math.Abs(target - from);
            if (distance < 1) { Settle(); return; }

            // Animate the clip, not the form: the first field stays anchored below its header.
            duration = Math.Max(65, Math.Clamp(160 + fullHeight / 9, 160, 240) * Math.Sqrt(Math.Min(1, distance / Math.Max(1, fullHeight))));
            elapsed = 0;
            lastFrame = 0;
            animating = true;
            FinishDisclosureMotion += Settle;
            CompositionTarget.Rendering += Frame;
        }

        void FirstLayout(object? sender, object args)
        {
            if (!waitingForLayout || viewport is null || body is null) return;
            Stop();
            Animate(viewport.ActualHeight, body.ActualHeight, true);
        }

        void Change(bool open)
        {
            if (viewport is null || body is null || toggle is null) return;
            if (!open && FocusManager.GetFocusedElement(row.XamlRoot) is DependencyObject focused)
            {
                for (var node = focused; node != null; node = VisualTreeHelper.GetParent(node))
                    if (node == viewport) { toggle.Focus(focused is Control { FocusState: FocusState.Keyboard } ? FocusState.Keyboard : FocusState.Programmatic); break; }
            }
            var hidden = viewport.Visibility == Visibility.Collapsed;
            var from = hidden ? 0 : viewport.ActualHeight;
            Stop();
            if (!AnimationsEnabled || row.ActualWidth <= 0) { Settle(); return; }
            viewport.Height = from;
            viewport.Visibility = Visibility.Visible;
            viewport.IsHitTestVisible = open;
            HeaderCorners(true);
            if (open && (hidden || body.ActualHeight <= 0))
            {
                // A collapsed TextBox template has no reliable desired height before its first layout.
                waitingForLayout = true;
                row.LayoutUpdated += FirstLayout;
                FinishDisclosureMotion += Settle;
            }
            else Animate(from, body.ActualHeight, open);
        }

        void BodyResized(object sender, SizeChangedEventArgs e)
        {
            if (animating && row.IsExpanded && Math.Abs(target - e.NewSize.Height) > 1) Change(true);
        }

        row.Loaded += (_, _) =>
        {
            var root = (Grid)VisualTreeHelper.GetChild(row, 0);
            toggle = (ToggleButton)root.FindName("ExpanderHeader");
            viewport = (Border)root.FindName("ExpanderContentClip");
            body = (Border)root.FindName("ExpanderContent");
            var radius = row.CornerRadius;
            body.CornerRadius = new CornerRadius(0, 0, radius.BottomRight, radius.BottomLeft);
            body.SizeChanged += BodyResized;
            Settle();
        };
        row.Unloaded += (_, _) =>
        {
            Stop();
            if (body != null) body.SizeChanged -= BodyResized;
            viewport = body = null;
            toggle = null;
        };
        row.Expanding += (_, _) => Change(true);
        row.Collapsed += (_, _) => Change(false);
        return row;
    }
}
