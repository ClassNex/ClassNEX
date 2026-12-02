using System.Globalization;
using System.Text.Json;

namespace ClassNex.Models;

/// <summary>从用户选择的 ClassIsland 气象资料中提取的单次观测；不保留凭据、地址或完整设置文件。</summary>
/// <param name="ObservedAt">来源给出的观测或更新时间。</param>
/// <param name="Place">用户设置的城市显示名。</param>
/// <param name="Condition">来源天气代码的中文名称。</param>
/// <param name="Celsius">摄氏温度。</param>
/// <param name="Alerts">该观测附带的预警标题；不代表持续有效。</param>
public sealed record WidgetWeatherReport(DateTimeOffset ObservedAt, string? Place, string? Condition, double? Celsius, string? Alerts)
{
    private static readonly string[] Observations = ["晴", "多云", "阴", "阵雨", "雷阵雨", "雷阵雨并伴有冰雹", "雨夹雪", "小雨", "中雨", "大雨", "暴雨", "大暴雨", "特大暴雨", "阵雪", "小雪", "中雪", "大雪", "暴雪", "雾", "冻雨", "沙尘暴", "小雨-中雨", "中雨-大雨", "大雨-暴雨", "暴雨-大暴雨", "大暴雨-特大暴雨", "小雪-中雪", "中雪-大雪", "大雪-暴雪", "浮尘", "扬沙", "强沙尘暴", "飑", "龙卷风", "弱高吹雪", "轻雾"];

    /// <summary>读取用户明确选择的本地 JSON 快照；不保存文件路径，不跟踪原安装。</summary>
    public static WidgetWeatherReport ReadClassIslandFile(string path)
    {
        if (!Path.IsPathFullyQualified(path) || path.StartsWith(@"\\", StringComparison.Ordinal) || path.StartsWith("//", StringComparison.Ordinal))
            throw new InvalidDataException("请选择本机的天气资料文件。");
        using var stream = File.OpenRead(path);
        if (stream.Length is <= 0 or > 16 * 1024 * 1024) throw new InvalidDataException("气象资料文件大小不正确。");
        using var doc = JsonDocument.Parse(stream, new() { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
        return FromClassIsland(doc.RootElement) ?? throw new InvalidDataException("没有找到带观测时间的 ClassIsland 天气或预警记录。");
    }

    /// <summary>提取 ClassIsland Settings.json 中的 LastWeatherInfo，亦接受原始气象响应。</summary>
    public static WidgetWeatherReport? FromClassIsland(JsonElement source)
    {
        static JsonElement Get(JsonElement obj, string name) => obj.ValueKind == JsonValueKind.Object && obj.TryGetProperty(name, out var item) ? item : default;
        static string? Value(JsonElement item, int limit = 90)
        {
            var s = item.ValueKind switch { JsonValueKind.String => item.GetString()?.Trim(), JsonValueKind.Number => item.GetRawText(), _ => null };
            return string.IsNullOrWhiteSpace(s) ? null : s[..Math.Min(s.Length, limit)];
        }
        var weather = Get(source, "LastWeatherInfo");
        if (weather.ValueKind != JsonValueKind.Object) weather = source;
        var current = Get(weather, "current");
        DateTimeOffset timestamp;
        if (!DateTimeOffset.TryParse(Value(Get(current, "pubTime")), CultureInfo.InvariantCulture, DateTimeStyles.AssumeLocal, out timestamp) || timestamp.Year < 2000)
        {
            if (!long.TryParse(Value(Get(weather, "updateTime")), out var unix) || unix is < 946684800000 or > 253402300799999) return null;
            timestamp = DateTimeOffset.FromUnixTimeMilliseconds(unix);
        }
        string? condition = !int.TryParse(Value(Get(current, "weather")), out var code) ? null : code switch
        {
            >= 0 and < 36 => Observations[code], 53 => "霾", 301 => "雨", 302 => "雪", _ => null
        };
        var temperature = Get(current, "temperature");
        double? celsius = null;
        if (double.TryParse(Value(Get(temperature, "value")), NumberStyles.Float, CultureInfo.InvariantCulture, out var degrees) && degrees is >= -100 and <= 120)
        {
            var unit = Value(Get(temperature, "unit"));
            if (unit is "℃" or "°C" or "C" or "c" or null) celsius = degrees;
            else if (unit is "℉" or "°F" or "F") celsius = (degrees - 32) / 1.8;
        }
        var entries = Get(weather, "alerts");
        string? alerts = entries.ValueKind == JsonValueKind.Array ? string.Join("、", entries.EnumerateArray().Select(a => Value(Get(a, "title")) ?? Value(Get(a, "type"))).OfType<string>().Take(4)) : null;
        if (string.IsNullOrWhiteSpace(alerts)) alerts = null;
        if (celsius == null && condition == null && alerts == null) return null;
        return new(timestamp, Value(Get(source, "CityName"), 48), condition, celsius, alerts);
    }
}
