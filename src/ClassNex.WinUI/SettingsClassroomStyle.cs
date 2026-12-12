using ClassNex.Models;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.Graphics.Imaging;
using Windows.Storage;
using Windows.Storage.Pickers;
using Windows.UI;
using System.Runtime.InteropServices;

namespace ClassNex.WinUI;

public sealed partial class NativeSettingsWindow
{
    private void FontRows(string prefix, Func<AppSettings, ClassroomFont?> get, Action<AppSettings, ClassroomFont?> set)
    {
        ClassroomFont Read(AppSettings s) => get(s) ?? new();
        void Update(AppSettings s, ClassroomFont f) => set(s, f == new ClassroomFont() ? null : f);
        Section("字体与字号");
        var names = _bridge.InstalledFonts();
        var families = Target(prefix + "Family", "字体", new ComboBox { ItemsSource = names.Prepend("继承默认字体").ToArray(), Width = 208, IsTextSearchEnabled = true });
        _bindings.Add(s => families.SelectedIndex = Array.FindIndex(names, n => string.Equals(n, Read(s).Family, StringComparison.OrdinalIgnoreCase)) + 1);
        families.SelectionChanged += (_, _) =>
        {
            if (_refreshing || families.SelectedIndex < 0) return;
            var family = families.SelectedIndex == 0 ? null : names[families.SelectedIndex - 1];
            Edit(s => Update(s, Read(s) with { Family = family }));
        };
        Row("字体", "未安装的字体自动回退。", families);
        Choice(prefix + "Weight", "字重", ["继承", "细", "常规", "中等", "半粗", "粗"],
            s => Math.Max(0, Array.IndexOf(new int?[] { null, 300, 400, 500, 600, 700 }, Read(s).Weight)),
            (s, v) => Update(s, Read(s) with { Weight = new int?[] { null, 300, 400, 500, 600, 700 }[v] }));
        var samples = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12, VerticalAlignment = VerticalAlignment.Center };
        void Size(string key, string title, string example, int fallback, Func<ClassroomFont, int?> read, Func<ClassroomFont, int?, ClassroomFont> change)
        {
            var number = Target(prefix + key, title, new NumberBox { Minimum = 8, Maximum = 72, PlaceholderText = "继承", Width = 116, SpinButtonPlacementMode = NumberBoxSpinButtonPlacementMode.Compact });
            var sample = new TextBlock { Text = example, VerticalAlignment = VerticalAlignment.Center }; samples.Children.Add(sample);
            _bindings.Add(s =>
            {
                var font = Read(s); var value = read(font); var global = s.OverlayFont ?? new();
                var next = (double?)value ?? double.NaN;
                if (!number.Value.Equals(next)) number.Value = next;
                sample.FontSize = Math.Clamp(value ?? read(global) ?? fallback, 8, 72);
                sample.FontFamily = new FontFamily(font.Family ?? global.Family ?? "Segoe UI");
                sample.FontWeight = new Windows.UI.Text.FontWeight { Weight = (ushort)Math.Clamp(font.Weight ?? global.Weight ?? 400, 100, 900) };
            });
            number.ValueChanged += (_, args) => { if (!_refreshing) Edit(s => Update(s, change(Read(s), double.IsFinite(args.NewValue) ? (int)Math.Round(args.NewValue) : null))); };
            Row(title, "", number);
        }
        Size("Secondary", "次级字号", "周一", 14, f => f.Secondary, (f, v) => f with { Secondary = v });
        Size("Body", "正文字号", "语文", 16, f => f.Body, (f, v) => f with { Body = v });
        Size("Emphasis", "强调字号", "体育", 18, f => f.Emphasis, (f, v) => f with { Emphasis = v });
        Size("Large", "大号字号", "09:20", 20, f => f.Large, (f, v) => f with { Large = v });
        _body.Children.Add(new Viewbox { Child = samples, StretchDirection = StretchDirection.DownOnly, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(12) });
        ActionRow(prefix + "Reset", "恢复默认字体与字号", "重置", () => { CommitInputs(); Edit(s => set(s, null)); });
    }

    private void ColorRow(string id, string label, Func<AppSettings, string?> get, Action<AppSettings, string?> set) =>
        Row(label, "", ColorButton(id, label, get, set));

    private Button ColorButton(string id, string label, Func<AppSettings, string?> get, Action<AppSettings, string?> set, bool swatch = false)
    {
        var button = Target(id, label, new Button());
        if (swatch)
        {
            var preview = new Border { Width = 28, Height = 28, CornerRadius = new CornerRadius(2) };
            var group = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
            group.Children.Add(preview); group.Children.Add(new FontIcon { Glyph = "\uE70D", FontSize = 10 });
            button.Content = group; button.Padding = new Thickness(1, 1, 8, 1);
            _bindings.Add(s => preview.Background = get(s) is { Length: 7 or 9 } raw && raw[0] == '#' && uint.TryParse(raw.AsSpan(1), System.Globalization.NumberStyles.HexNumber, null, out var argb)
                ? new SolidColorBrush(Color.FromArgb(raw.Length == 9 ? (byte)(argb >> 24) : (byte)255, (byte)(argb >> 16), (byte)(argb >> 8), (byte)argb))
                : WidgetBrush("TextFillColorPrimaryBrush"));
        }
        else _bindings.Add(s => button.Content = get(s) is { Length: > 0 } value && value != "system" ? value : "跟随主题");
        button.Click += (_, _) =>
        {
            var value = get(_bridge.ReadSettings());
            var initial = value is { Length: 7 or 9 } && value[0] == '#' && uint.TryParse(value.AsSpan(1), System.Globalization.NumberStyles.HexNumber, null, out var c)
                ? Color.FromArgb(value.Length == 9 ? (byte)(c >> 24) : (byte)255, (byte)(c >> 16), (byte)(c >> 8), (byte)c)
                : new Windows.UI.ViewManagement.UISettings().GetColorValue(Windows.UI.ViewManagement.UIColorType.Accent);
            var picker = new ColorPicker { Color = initial, IsAlphaEnabled = true, IsHexInputVisible = true, Width = 250 };
            var reset = new Button { Content = "跟随主题", HorizontalAlignment = HorizontalAlignment.Stretch };
            var panel = new StackPanel { Spacing = 4 }; panel.Children.Add(picker); panel.Children.Add(reset);
            var flyout = new Flyout { Content = panel };
            var timer = DispatcherQueue.CreateTimer(); timer.Interval = TimeSpan.FromMilliseconds(80); timer.IsRepeating = false;
            var dirty = false;
            void Save()
            {
                timer.Stop(); if (!dirty || !button.IsLoaded) return; dirty = false;
                var color = picker.Color;
                Edit(s => set(s, $"#{color.A:X2}{color.R:X2}{color.G:X2}{color.B:X2}"));
            }
            timer.Tick += (_, _) => Save(); picker.ColorChanged += (_, _) => { dirty = true; timer.Start(); };
            reset.Click += (_, _) => { dirty = false; Edit(s => set(s, null)); flyout.Hide(); };
            flyout.Closed += (_, _) => Save(); flyout.ShowAt(button);
        };
        return button;
    }

    private async Task<StorageFile?> SelectImage()
    {
        var picker = new FileOpenPicker();
        foreach (var extension in new[] { ".png", ".jpg", ".jpeg", ".bmp" }) picker.FileTypeFilter.Add(extension);
        WinRT.Interop.InitializeWithWindow.Initialize(picker, WinRT.Interop.WindowNative.GetWindowHandle(this));
        return await picker.PickSingleFileAsync();
    }

    private async Task ExtractAccent(bool wallpaper)
    {
        var file = wallpaper ? await WallpaperAccent.CurrentAsync() : await SelectImage();
        if (file == null) return;
        var accent = await WallpaperAccent.ReadAsync(file);
        if (!_closed) Edit(s => { s.AccentSource = wallpaper ? "wallpaper" : "image"; s.ExtractedAccent = accent; });
    }
}

public static class WallpaperAccent
{
    [DllImport("user32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern bool SystemParametersInfoW(uint action, uint length, System.Text.StringBuilder path, uint flags);

    public static async Task<StorageFile> CurrentAsync()
    {
        var path = new System.Text.StringBuilder(32768);
        if (!SystemParametersInfoW(0x73, (uint)path.Capacity, path, 0) || !File.Exists(path.ToString())) throw new IOException("无法读取桌面壁纸，请改为从图片取色。");
        return await StorageFile.GetFileFromPathAsync(path.ToString());
    }

    public static async Task<string> ReadAsync(StorageFile file)
    {
        using var stream = await file.OpenReadAsync();
        var decoder = await BitmapDecoder.CreateAsync(stream);
        var data = await decoder.GetPixelDataAsync(BitmapPixelFormat.Rgba8, BitmapAlphaMode.Straight, new BitmapTransform { ScaledWidth = 48, ScaledHeight = 48 },
            ExifOrientationMode.IgnoreExifOrientation, ColorManagementMode.ColorManageToSRgb);
        var pixels = data.DetachPixelData();
        var groups = Enumerable.Range(0, pixels.Length / 4).Select(i => i * 4).Where(i => pixels[i + 3] > 128)
            .GroupBy(i => (pixels[i] >> 5, pixels[i + 1] >> 5, pixels[i + 2] >> 5));
        var group = groups.MaxBy(g => g.Count() * (1 + new[] { g.Key.Item1, g.Key.Item2, g.Key.Item3 }.Max() - new[] { g.Key.Item1, g.Key.Item2, g.Key.Item3 }.Min()));
        if (group == null) throw new IOException("图片中没有可用颜色。");
        int Channel(int offset) => (int)group.Average(i => pixels[i + offset]);
        return $"#FF{Channel(0):X2}{Channel(1):X2}{Channel(2):X2}";
    }
}
