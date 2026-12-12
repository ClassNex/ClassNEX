using ClassNex.Models;
using ClassNex.Services;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Windows.ApplicationModel.DataTransfer;

namespace ClassNex.WinUI;

public sealed partial class NativeSettingsWindow
{
    private void AddWidgetRows(StackPanel master, List<WidgetConfig> sorted, Action<string, int, int?> insert)
    {

        const string rowFormat = "ClassNEX.WidgetRow";

        int? draggedRow = null;
        var rows = sorted.Select(w => w.Row).Distinct().DefaultIfEmpty(0).ToArray();
        void MoveRow(int row, int target)
        {
            var order = rows.ToList();
            if (!order.Remove(row)) return;
            order.Insert(Math.Clamp(target, 0, order.Count), row);
            if (order.SequenceEqual(rows)) return;
            ChangeWidgetLayout(items =>
            {
                if (!items.SequenceEqual(sorted)) return;
                var selected = items[_widgetIndex];
                var next = order.SelectMany(id => items.Where(w => w.Row == id)).ToList();
                foreach (var w in next) w.Row = order.IndexOf(w.Row);
                items.Clear(); items.AddRange(next); _widgetIndex = items.IndexOf(selected);
            });
        }
        for (var line = 0; line < rows.Length; line++)
        {
            var row = rows[line];
            var lineIndex = line;
            var surface = Target("WidgetStrip_" + line, $"第 {line + 1} 行", new Grid
            {
                Background = _clearSurface, AllowDrop = true, Height = 40
            });
            surface.ColumnDefinitions.Add(new() { Width = new GridLength(20) });
            surface.ColumnDefinitions.Add(new() { Width = new GridLength(1, GridUnitType.Star) });
            surface.ColumnDefinitions.Add(new() { Width = new GridLength(20) });
            void OpenLibrary()
            {
                CommitInputs(); _widgetIndex = Math.Max(0, sorted.FindLastIndex(w => w.Row == row));
                _widgetLibrary = true; _widgetSelected = false; _widgetAdvanced = false; RenderPage();
            }
            var rowMenu = WidgetLayoutMenu();
            rowMenu.Items.Insert(0, WidgetMenuItem("WidgetRowAdd_" + line, "在这一行添加组件", OpenLibrary));
            var rowUp = WidgetMenuItem("WidgetRowUp_" + line, "上移此行", () => MoveRow(row, lineIndex - 1)); rowUp.IsEnabled = line > 0;
            var rowDown = WidgetMenuItem("WidgetRowDown_" + line, "下移此行", () => MoveRow(row, lineIndex + 1)); rowDown.IsEnabled = line + 1 < rows.Length;
            rowMenu.Items.Insert(1, rowUp); rowMenu.Items.Insert(2, rowDown); rowMenu.Items.Insert(3, new MenuFlyoutSeparator());
            surface.ContextFlyout = rowMenu;
            var handle = Target("WidgetRowHandle_" + line, $"移动第 {line + 1} 行", new Button
            {
                Style = ButtonStyle("SubtleButtonStyle"), Width = 20, MinWidth = 0, Height = 40, Padding = new Thickness(0),
                CanDrag = true, Content = WidgetIcon("\uEE49", 14), Opacity = 0, Flyout = rowMenu
            });
            handle.DragStarting += (_, e) => { draggedRow = row; e.AllowedOperations = DataPackageOperation.Move; e.Data.SetData(rowFormat, "row"); };
            handle.DropCompleted += (_, _) => draggedRow = null;
            surface.PointerEntered += (_, _) => handle.Opacity = .8;
            surface.PointerExited += (_, _) => { if (handle.FocusState == FocusState.Unfocused) handle.Opacity = 0; };
            handle.GotFocus += (_, _) => handle.Opacity = 1; handle.LostFocus += (_, _) => handle.Opacity = 0;
            surface.Children.Add(handle);
            var strip = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
            var scroll = new ScrollViewer { Content = strip, HorizontalScrollMode = ScrollMode.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
                VerticalScrollMode = ScrollMode.Disabled, VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
                HorizontalContentAlignment = HorizontalAlignment.Center, IsTabStop = false };
            Grid.SetColumn(scroll, 1); surface.Children.Add(scroll); master.Children.Add(surface);
            var guide = new Border { Width = 3, Height = 30, Background = (Microsoft.UI.Xaml.Media.Brush)Application.Current.Resources["AccentFillColorDefaultBrush"],
                IsHitTestVisible = false, HorizontalAlignment = HorizontalAlignment.Left, Visibility = Visibility.Collapsed };
            Grid.SetColumnSpan(guide, 3); surface.Children.Add(guide);
            surface.DragLeave += (_, _) => guide.Visibility = Visibility.Collapsed;
            foreach (var (widget, index) in sorted.Select((widget, index) => (widget, index)).Where(x => x.widget.Row == row))
            {
                var name = WidgetRegistry.DisplayNameOf(widget.Type);
                var label = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 2, VerticalAlignment = VerticalAlignment.Center };
                label.Children.Add(WidgetIcon(WidgetRegistry.GlyphOf(widget.Type), 14));
                label.Children.Add(new TextBlock { Text = name, VerticalAlignment = VerticalAlignment.Center });
                var selected = _widgetSelected && index == _widgetIndex;
                var chip = Target("WidgetChip_" + index, name, new ToggleButton
                {
                    Content = label, Tag = index, CanDrag = true, IsChecked = selected,
                    Background = _clearSurface, BorderThickness = new Thickness(0), VerticalAlignment = VerticalAlignment.Center,
                    MinWidth = 0, Height = 34, Padding = new Thickness(8, 0, 8, 0), Opacity = widget.IsEnabled ? 1 : .55
                });
                var menu = new MenuFlyout();
                void Move(int offset) => ChangeWidgetLayout(items =>
                {
                    if (!items.SequenceEqual(sorted)) return;
                    _widgetIndex = index + offset; widget.Row = items[_widgetIndex].Row; items.RemoveAt(index); items.Insert(_widgetIndex, widget);
                    _widgetSelected = true; _widgetLibrary = false;
                });
                void Remove() => ChangeWidgetLayout(items => { if (items.SequenceEqual(sorted)) items.RemoveAt(index); });
                var up = WidgetMenuItem("WidgetPrev_" + index, "向前移动", () => Move(-1)); up.IsEnabled = index > 0;
                var down = WidgetMenuItem("WidgetNext_" + index, "向后移动", () => Move(1)); down.IsEnabled = index + 1 < sorted.Count;
                menu.Items.Add(up); menu.Items.Add(down);
                menu.Items.Add(WidgetMenuItem("WidgetDuplicate_" + index, "创建副本", () => ChangeWidgetLayout(items =>
                {
                    if (!items.SequenceEqual(sorted) || WidgetTree(items).Count() + WidgetTree(new[] { widget }).Count() > WidgetConfig.MaxNodes) return;
                    items.Insert(index + 1, widget.Copy()); _widgetIndex = index + 1; _widgetSelected = true; _widgetLibrary = false;
                })));
                menu.Items.Add(WidgetMenuItem("WidgetRemove_" + index, "移除组件", Remove));
                chip.ContextFlyout = menu;
                _bindings.Add(_ => ToolTipService.SetToolTip(chip, widget.Type == "text" && !string.IsNullOrWhiteSpace(widget.Text) ? widget.Text : name));
                chip.Checked += (_, _) => { if (_widgetLibrary || index != _widgetIndex) SelectWidget(index); };
                chip.Unchecked += (_, _) => { if (chip.IsLoaded && selected) { if (_widgetLibrary) SelectWidget(index); else chip.IsChecked = true; } };
                chip.DragStarting += (_, e) => { _dragWidget = widget; e.AllowedOperations = DataPackageOperation.Move; e.Data.SetData(InstanceFormat, "row"); };
                chip.DropCompleted += (_, _) => _dragWidget = null;
                strip.Children.Add(chip);
                if (!selected) continue;
                var more = WidgetIconButton("WidgetOptions_" + index, "更多选项…", "\uEBAC");
                more.Flyout = menu; more.Width = 28; strip.Children.Add(more);
                var remove = WidgetIconButton("WidgetRemove", "删除", "\uE61D", Remove); remove.Width = 28; strip.Children.Add(remove);
            }
            if (_widgetSelected && sorted.Count > 0 && sorted[_widgetIndex].Row == row)
            {
                var add = WidgetIconButton("WidgetStripAdd_" + line, "在这一行添加组件", "\uE00D", OpenLibrary);
                add.Width = 20; Grid.SetColumn(add, 2); surface.Children.Add(add);
            }
            DataPackageOperation Operation(DragEventArgs e) => e.DataView.Contains(WidgetTypeFormat) ? DataPackageOperation.Copy :
                draggedRow.HasValue && e.DataView.Contains(rowFormat) ? DataPackageOperation.Move :
                _dragWidget != null && e.DataView.Contains(InstanceFormat) ? DataPackageOperation.Move : DataPackageOperation.None;
            int Insertion(DragEventArgs e)
            {
                foreach (var chip in strip.Children.OfType<ToggleButton>())
                    if (e.GetPosition(chip).X < chip.ActualWidth / 2) return (int)chip.Tag;
                return sorted.FindLastIndex(w => w.Row == row) + 1;
            }
            surface.DragOver += (_, e) =>
            {
                var operation = Operation(e);
                if (operation == DataPackageOperation.None) return;
                var at = Insertion(e);
                var blocks = strip.Children.OfType<ToggleButton>();
                var next = blocks.FirstOrDefault(c => (int)c.Tag == at);
                var reference = next ?? blocks.LastOrDefault();
                var x = reference == null ? surface.ActualWidth / 2 : reference.TransformToVisual(surface).TransformPoint(default).X + (next == null ? reference.ActualWidth : 0);
                guide.Margin = new Thickness(Math.Clamp(x, 0, Math.Max(0, surface.ActualWidth - 3)), 0, 0, 0);
                guide.Visibility = Visibility.Visible;
                e.AcceptedOperation = operation; e.Handled = true;
            };
            surface.Drop += async (_, e) =>
            {
                guide.Visibility = Visibility.Collapsed;
                var operation = Operation(e);
                if (operation == DataPackageOperation.None) return;
                var before = Insertion(e); var moving = _dragWidget;
                e.AcceptedOperation = operation; e.Handled = true;
                if (draggedRow is { } sourceRow && e.DataView.Contains(rowFormat))
                {
                    var position = lineIndex + (e.GetPosition(surface).Y >= surface.ActualHeight / 2 ? 1 : 0);
                    MoveRow(sourceRow, position - (position > Array.IndexOf(rows, sourceRow) ? 1 : 0)); return;
                }
                if (operation == DataPackageOperation.Move && moving != null)
                {
                    var from = sorted.IndexOf(moving);
                    if (from >= 0 && moving.Row == row && (before == from || before == from + 1)) return;
                    ChangeWidgetLayout(items =>
                    {
                        if (!items.SequenceEqual(sorted) || !WidgetDrop.Place(items, moving, null, before, row)) return;
                        _widgetIndex = items.IndexOf(moving); _widgetLibrary = false; _widgetSelected = true; _widgetAdvanced = false;
                    });
                    return;
                }
                var deferral = e.GetDeferral();
                try { if (await e.DataView.GetDataAsync(WidgetTypeFormat) is string type && !_closed && surface.IsLoaded) insert(type, row, before); }
                finally { deferral.Complete(); }
            };
        }
    }
}
