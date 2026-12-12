using ClassNex.Models;
using ClassNex.Services;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Windows.ApplicationModel.DataTransfer;

namespace ClassNex.WinUI;

public sealed partial class NativeSettingsWindow
{
    private void AddWidgetRows(StackPanel master, List<WidgetConfig> sorted)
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
                CanDrag = true, Content = WidgetIcon("\uEE49", 14), Opacity = .75, Flyout = rowMenu
            });
            handle.DragStarting += (_, e) => { draggedRow = row; e.AllowedOperations = DataPackageOperation.Move; e.Data.SetData(rowFormat, "row"); };
            handle.DropCompleted += (_, _) => draggedRow = null;
            surface.PointerEntered += (_, _) => surface.Background = WidgetBrush("SubtleFillColorSecondaryBrush");
            surface.PointerExited += (_, _) => surface.Background = _clearSurface;
            surface.Children.Add(handle);
            var members = sorted.Where(w => w.Row == row).ToArray();
            BuildWidgetStrip(surface, sorted, members, null, row, rowFormat, () => draggedRow, (sourceRow, below) =>
            {
                var position = lineIndex + (below ? 1 : 0);
                MoveRow(sourceRow, position - (position > Array.IndexOf(rows, sourceRow) ? 1 : 0));
            });
            master.Children.Add(surface);
            if (_widgetSelected && sorted.Count > 0 && sorted[_widgetIndex].Row == row)
            {
                var add = WidgetIconButton("WidgetStripAdd_" + line, "在这一行添加组件", "\uE00D", OpenLibrary);
                add.Width = 20; add.Opacity = 0; Grid.SetColumn(add, 2); surface.Children.Add(add);
                surface.PointerEntered += (_, _) => add.Opacity = 1;
                surface.PointerExited += (_, _) => add.Opacity = 0;
                add.GotFocus += (_, _) => add.Opacity = 1;
            }
        }
    }
}
