using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;

namespace ClassNex.Services;

internal sealed partial class NativeDesktop
{
    private sealed partial class NativeVerification
    {
        private static bool DragSource(FrameworkElement element) => element.IsLoaded && !element.CanDrag &&
            element.ManipulationMode == Microsoft.UI.Xaml.Input.ManipulationModes.None && AutomationProperties.GetHelpText(element).Contains("Esc");
        private static bool DropTarget(FrameworkElement element) => element.IsLoaded && !element.AllowDrop &&
            AutomationProperties.GetHelpText(element).Contains("插入组件");

        private async Task VerifyWidgetStrip()
        {
            void Toggle(string id) => new ToggleButtonAutomationPeer(Need<ToggleButton>(Page, id)).Toggle();
            void Click(string id) => new ButtonAutomationPeer(Need<Button>(Page, id)).Invoke();
            double PreviewY() => Need<ScrollViewer>(Page, "WidgetPreview").TransformToVisual(Page).TransformPoint(default).Y;
            await Act("open-schedule-in-strip", () =>
            {
                AppServices.Settings.Widgets = [new() { Type = "date" }, new() { Type = "schedule", Order = 1, ExtraInfoType = 0 },
                    new() { Type = "text", Order = 2 }, new() { Type = "divider", Order = 3 },
                    new() { Type = "stack", Order = 4, Children = [new() { Type = "text" }, new() { Type = "group", Order = 1, Children = [new() { Type = "divider" }] }] }];
                AppServices.SaveSettings(); Settings.SelectWidget(1); Settings.NavigateTo("widget-layout");
            });
            await Check("schedule-opens-both-groups", () => Find<ComboBox>(Page, "WidgetExtraInfo") is { SelectedIndex: 0 } choice && Shown(choice) &&
                Find<Expander>(Page, "WidgetCountdownOptions") is { IsExpanded: true } && Find<ToggleSwitch>(Page, "WidgetCountdown") is { IsOn: true }, 4500);
            await Task.Delay(350);
            await Snapshot("native-widget-schedule.png", () => Settings.Content, true);
            var y = await Ui(PreviewY);
            await Act("edit-schedule-info-and-scroll", () =>
            {
                Need<ComboBox>(Page, "WidgetExtraInfo").SelectedIndex = 3;
                var scroll = Need<ScrollViewer>(Page, "WidgetDetailScroll"); scroll.ChangeView(null, scroll.ScrollableHeight, null, true);
            });
            await Check("schedule-preview-stays-fixed", () => Math.Abs(y - PreviewY()) < .01 && Need<ScrollViewer>(Page, "WidgetDetailScroll").VerticalOffset > 0 &&
                Find<ComboBox>(Page, "WidgetTomorrow") is { } tomorrow && Shown(tomorrow), 4500);
            await Act("edit-next-day-mode", () => Need<ComboBox>(Page, "WidgetTomorrow").SelectedIndex = 1);
            await Check("schedule-options-persist", () => SettingsService.Load().Widgets[1] is { ExtraInfoType: 3, TomorrowScheduleShowMode: 1 }, 4000);
            await Act("select-stack", () => Toggle("WidgetChip_4"));
            await Check("selected-container-shows-children-action", () => Find<Button>(Page, "WidgetOpenChildren") is { } action && Shown(action), 4000);
            await Act("open-stack-children", () => Click("WidgetOpenChildren"));
            await Check("container-has-child-strip-and-library", () => Find<Grid>(Page, "WidgetChildren") is { } children && DropTarget(children) &&
                Find<ToggleButton>(Page, "WidgetChild_1") is { } chip && DragSource(chip) && Shown(chip) && Find<SelectorBar>(Page, "WidgetLibrary") is { Items.Count: 2 } &&
                Find<Button>(Page, "WidgetAdd_divider") is { } divider && DragSource(divider) && Shown(divider), 4000);
            await Snapshot("native-widget-children.png", () => Settings.Content, true);
            await Act("select-nested-container", () => Toggle("WidgetChild_1"));
            await Check("nested-container-has-own-toolbar", () => Find<ToggleButton>(Page, "WidgetChild_1") is { IsChecked: true } && Find<Button>(Page, "WidgetOpenChildren") is { } open && Shown(open), 4000);
            await Act("open-nested-container", () => Click("WidgetOpenChildren"));
            await Check("nested-group-only-shows-own-items", () => Find<ToggleButton>(Page, "WidgetChild_1") == null && Find<ToggleButton>(Page, "WidgetChild_0") != null && Find<Button>(Page, "WidgetChildBack") is { } back && Shown(back), 4000);
            await Act("back-to-parent-strip", () => Click("WidgetChildBack"));
            await Check("return-restores-parent-selection", () => Find<ToggleButton>(Page, "WidgetChip_4") is { IsChecked: true } && Find<ToggleButton>(Page, "WidgetChild_1") != null && Find<Button>(Page, "WidgetChildBack") == null, 4000);
            await Act("close-child-strip", () => Click("WidgetChildrenClose"));
            await Check("closing-strip-keeps-hierarchy", () => Find<Grid>(Page, "WidgetChildren") == null && SettingsService.Load().Widgets[4].Children is [{ Type: "text" }, { Children: [{ Type: "divider" }] }], 4000);
        }

        private async Task VerifyWidgetList()
        {
            var saved = await Ui(() => AppServices.Settings.Widgets.Select(w => w.Copy()).ToList());
            ListView? List() => Find<ListView>(Page, "WidgetSelection");
            MenuFlyout LayoutMenu() => (MenuFlyout)Need<ScrollViewer>(Page, "WidgetPreview").ContextFlyout;
            MenuFlyoutItem OrderMode() => LayoutMenu().Items.OfType<MenuFlyoutItem>().Single(i => Microsoft.UI.Xaml.Automation.AutomationProperties.GetAutomationId(i) == "WidgetOrderMode");
            void Click(string id) => new ButtonAutomationPeer(Need<Button>(Page, id)).Invoke();
            const string note = "本周值日班长";
            try
            {
                await VerifyWidgetStrip();
                await Act("open-widgets-with-known-order", () =>
                {
                    AppServices.Settings.Widgets = [new() { Type = "clock", Order = 0 }, new() { Type = "text", Text = "班级公告", Order = 1 }];
                    AppServices.SaveSettings(); Settings.SelectWidget(0); Settings.NavigateTo("widget-layout");
                });
                var depth = await Ui(() => Frame.BackStackDepth);
                static Windows.Foundation.Point Origin(FrameworkElement target, UIElement relative) => target.TransformToVisual(relative).TransformPoint(default);
                await Check("widgets-start-in-horizontal-desktop-order", () =>
                    Find<ScrollViewer>(Page, "WidgetPreview") is { IsLoaded: true } && OrderMode().Text == "顺序列表" && Find<Grid>(Page, "WidgetStrip_0") is { } strip && DropTarget(strip) &&
                    Find<ToggleButton>(Page, "WidgetChip_0") is { IsChecked: true } left && DragSource(left) && Find<ToggleButton>(Page, "WidgetChip_1") is { } right && DragSource(right) &&
                    Shown(left) && Shown(right) && Math.Abs(Origin(left, strip).Y - Origin(right, strip).Y) <= 1 && Origin(left,strip).X + left.ActualWidth <= Origin(right,strip).X &&
                    Find<ComboBox>(Page, "WidgetPresetSelection") is { IsEnabled: true } presets && Shown(presets) && List() == null, 5000);
                await Act("select-text-in-horizontal-strip", () => new ToggleButtonAutomationPeer(Need<ToggleButton>(Page, "WidgetChip_1")).Toggle());
                await Check("horizontal-selection-opens-matching-instance", () => Find<ToggleButton>(Page, "WidgetChip_1")?.IsChecked == true &&
                    Find<TextBox>(Page, "WidgetText") is { Text: "班级公告" } field && Shown(field), 4000);
                await Snapshot("native-widget-text.png", () => Settings.Content, true);
                async Task MoveLine(string step, string direction)
                {
                    MenuFlyout Menu() => (MenuFlyout)Need<Button>(Page, "WidgetOptions_1").Flyout;
                    await Act(step + "-open", () => Click("WidgetOptions_1"));
                    await Check(step + "-menu", () => Menu().IsOpen && Shown(Menu().Items.OfType<MenuFlyoutItem>().Single(i => i.Text == direction)), 4000);
                    await Act(step, () => new MenuFlyoutItemAutomationPeer(Menu().Items.OfType<MenuFlyoutItem>().Single(i => i.Text == direction)).Invoke());
                }
                await MoveLine("split-horizontal-row", "向下移动一行");
                await Check("split-rows-persist", () => SettingsService.Load().Widgets is [{ Type: "clock", Row: 0 }, { Type: "text", Row: 1 }], 4000,
                    () => string.Join(" / ", AppServices.Settings.Widgets.Select(w => $"{w.Type}:{w.Row}")));
                await Check("separate-rows-have-separate-visible-strips", () => Find<Grid>(Page, "WidgetStrip_0") is { } above && Find<Grid>(Page, "WidgetStrip_1") is { } below && DropTarget(below) &&
                    Shown(above) && Shown(below) && Origin(above, Page).Y + above.ActualHeight <= Origin(below, Page).Y + .001 &&
                    SettingsService.Load().Widgets is [{ Type: "clock", Row: 0 }, { Type: "text", Row: 1 }], 4000);
                await Snapshot("native-widget-rows.png", () => Settings.Content, true);
                await MoveLine("combine-horizontal-rows", "向上移动一行");
                await Check("merged-horizontal-row-drops-empty-strip", () => Find<Grid>(Page, "WidgetStrip_1") == null && Find<ToggleButton>(Page, "WidgetChip_1") is { IsChecked: true }, 4000);
                await Act("open-per-row-library", () => Click("WidgetStripAdd_0"));
                await Check("row-add-opens-component-library", () => Find<Button>(Page, "WidgetAdd_text") is { IsEnabled: true } add && Shown(add) && Find<ToggleButton>(Page, "WidgetChip_1")?.IsChecked == false, 4000);
                await Snapshot("native-widget-library.png", () => Settings.Content, true);
                await Act("restore-clock-inspector-from-row", () => new ToggleButtonAutomationPeer(Need<ToggleButton>(Page, "WidgetChip_0")).Toggle());
                await Check("row-returns-from-library-to-clock", () => Find<ToggleSwitch>(Page, "WidgetSeconds") is { } originalClock && Shown(originalClock) && Frame.BackStackDepth == depth, 4000);
                await Act("open-layout-context-menu", () => LayoutMenu().ShowAt(Need<ScrollViewer>(Page, "WidgetPreview")));
                await Check("order-action-available", () => LayoutMenu().IsOpen && Shown(OrderMode()), 4000);
                await Act("use-accessible-order-list", () => new MenuFlyoutItemAutomationPeer(OrderMode()).Invoke());
                await Check("widget-list-and-selected-inspector", () => List() is { Items.Count: 2, SelectedIndex: 0, CanDragItems: false } order && order.Items.OfType<ListViewItem>().All(DragSource) &&
                    Shown(List()!) && Find<Grid>(Page, "WidgetStrip_0") == null && Find<SelectorBar>(Page, "WidgetLibrary") is { Items.Count: 3 } && Find<ToggleSwitch>(Page, "WidgetSeconds") is { } seconds && Shown(seconds), 4000);
                await Act("open-component-library", () => { var tabs = Need<SelectorBar>(Page, "WidgetLibrary"); tabs.SelectedItem = tabs.Items[0]; });
                await Check("widget-library-has-drag", () => Find<Button>(Page, "WidgetAdd_text") is { IsEnabled: true } text && DragSource(text) && Find<TextBox>(Page, "WidgetText") == null, 4000);
                await Act("click-does-not-insert", () => Click("WidgetAdd_text"));
                await Check("click-keeps-layout", () => AppServices.Settings.Widgets.Count == 2, 4000);
                await Act("inspect-new-blank-text", () => { AppServices.Widgets.Add("text"); Settings.SelectWidget(2); });
                await Check("new-widget-selected-in-place", () => List() is { Items.Count: 3, SelectedIndex: 2 } && Frame.BackStackDepth == depth &&
                    Find<TextBox>(Page, "WidgetText") is { } field && Shown(field) && SettingsService.Load().Widgets.Select(w => w.Type).SequenceEqual(new[] { "clock", "text", "text" }), 4000);
                await Act("edit-new-text-only", () =>
                {
                    var field = Need<TextBox>(Page, "WidgetText"); field.Focus(FocusState.Keyboard); field.Text = note;
                    Need<Button>(Page, "WidgetCopy").Focus(FocusState.Keyboard);
                });
                await Check("editing-one-widget-preserves-its-neighbor", () => SettingsService.Load().Widgets is [_, { Text: "班级公告" }, { Text: note }], 4000);
                await Act("duplicate-text-component", () => Click("WidgetCopy"));
                await Check("widget-copy-keeps-text-and-selection", () => List() is { SelectedIndex: 3 } &&
                    SettingsService.Load().Widgets is [_, _, { Text: note }, { Text: note }], 4000);
                await Act("hide-widget-copy", () => new ToggleSwitchAutomationPeer(Need<ToggleSwitch>(Page, "WidgetEnabled")).Toggle());
                await Check("hiding-copy-leaves-original-visible", () => Find<ToggleSwitch>(Page, "WidgetEnabled") is { IsOn: false, IsEnabled: true } &&
                    Find<TextBlock>(Page, "WidgetEnabled_State") is { Text: "关" } state && Shown(state) &&
                    SettingsService.Load().Widgets is [_, _, { IsEnabled: true }, { IsEnabled: false }], 4000);
                await Act("move-widget-copy-up", () => Click("WidgetUp"));
                await Check("widget-move-keeps-selected-instance", () => List() is { SelectedIndex: 2 } &&
                    SettingsService.Load().Widgets is [{ Order: 0 }, { Order: 1 }, { Order: 2, IsEnabled: false, Text: note }, { Order: 3, IsEnabled: true, Text: note }], 4000);
                await Act("remove-selected-widget-copy", () => Click("WidgetRemove"));
                await Check("widget-remove-preserves-original", () => List() is { Items.Count: 3, SelectedIndex: 2 } &&
                    SettingsService.Load().Widgets is [_, { Text: "班级公告" }, { IsEnabled: true, Text: note }], 4000);
                await Act("select-clock-in-master-list", () => Need<ListView>(Page, "WidgetSelection").SelectedIndex = 0);
                await Check("widget-list-switches-properties-without-navigation", () => List() is { SelectedIndex: 0 } && Frame.BackStackDepth == depth &&
                    Find<ToggleSwitch>(Page, "WidgetSeconds") is { } clock && Shown(clock) && Find<TextBox>(Page, "WidgetText") == null, 4000);
                await Act("move-clock-to-new-row", () => { var row = Need<ComboBox>(Page, "WidgetRow"); row.SelectedIndex = row.Items.Count - 1; });
                await Check("moving-widget-to-new-row-preserves-its-inspector", () => List() is { SelectedIndex: 2, SelectedItem: ListViewItem { Content: string title } } &&
                    title.Contains("第 2 行") && Find<ComboBox>(Page, "WidgetRow") is { SelectedIndex: 1 } && Find<ToggleSwitch>(Page, "WidgetSeconds") != null &&
                    SettingsService.Load().Widgets is [{ Row: 0, Text: "班级公告" }, { Row: 0, Text: note }, { Row: 1, Type: "clock" }], 4000);
                await Act("return-clock-to-existing-row", () => Need<ComboBox>(Page, "WidgetRow").SelectedIndex = 0);
                await Check("empty-widget-row-is-removed-without-changing-other-instances", () => Find<ComboBox>(Page, "WidgetRow") is { Items.Count: 2, SelectedIndex: 0 } &&
                    Frame.BackStackDepth == depth && SettingsService.Load().Widgets is [{ Row: 0, Text: "班级公告" }, { Row: 0, Text: note }, { Row: 0, Type: "clock" }], 4000);
                await VerifyWidgetAppearanceAndGestures();
            }
            finally
            {
                await Ui(() => { Settings.NavigateTo("widgets"); AppServices.Settings.Widgets = saved; AppServices.SaveSettings(); return true; });
            }
            await VerifyWidgetPresetControls();
            await VerifyWidgetClassroomPeriods();
        }
    }
}
