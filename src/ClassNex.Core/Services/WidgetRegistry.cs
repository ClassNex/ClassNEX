namespace ClassNex.Services;

/// <summary>组件库用以展示一种可添加组件的静态信息。</summary>
/// <param name="Type">存储在 WidgetConfig 中的稳定类型键。</param>
/// <param name="DisplayName">在组件选择器中显示的名称。</param>
/// <param name="Description">简短说明该组件向课堂展示什么。</param>
/// <param name="Glyph">供使用相应图标字体的宿主绘制的字形。</param>
public sealed record WidgetTypeInfo(string Type, string DisplayName, string Description, string Glyph);

/// <summary>内置桌面组件类型目录；不持有窗口、控件或组件实例。</summary>
public static class WidgetRegistry
{
    /// <summary>设置与编辑器共用的组件库顺序和 Fluent System Icons 字形。</summary>
    public static IReadOnlyList<WidgetTypeInfo> CatalogTypes { get; } = Array.AsReadOnly<WidgetTypeInfo>([
        new("text", "文本", "显示自定义文本。", "\uF323"),
        new("divider", "分割线", "显示一个分割线，视觉上对组件进行分组。", "\uF023"),
        new("schedule", "课程表", "显示当前的课程表信息。", "\uE751"),
        new("date", "日期", "显示今天的日期和星期。", "\uE304"),
        new("clock", "时钟", "显示现在的时间，支持精确到秒。", "\uE31C"),
        new("weather", "天气简报", "显示当前的天气概况和气象预警。", "\uF465"),
        new("countdown", "倒计时", "显示距离某一天的倒计时。", "\uF361"),
        new("carousel", "轮播容器", "轮播多个组件。", "\uEFC9"),
        new("scroll", "滚动容器", "滚动显示组件内的内容。", "\uF279"),
        new("group", "分组容器", "将多个组件组合到一个组件中显示。", "\uE92F"),
        new("stack", "堆叠容器", "将多个容器堆叠显示。", "\uF04F"),
    ]);

    /// <summary>包括早期 ClassNEX 布局仍使用的当前／下节课组件。</summary>
    public static readonly IReadOnlyList<WidgetTypeInfo> Types = Array.AsReadOnly<WidgetTypeInfo>([.. CatalogTypes,
        new("nextclass", "当前 / 下节课", "显示正在上的课或下一节课。", "\uE751")]);

    /// <summary>此类型是否可以承载子组件。</summary>
    public static bool IsContainer(string type) => type is "carousel" or "scroll" or "group" or "stack";

    /// <summary>按名称、说明或类型筛选组件。分类 0 为全部，1 为内容，2 为容器。</summary>
    public static IEnumerable<WidgetTypeInfo> Filter(string? query, int category = 0) => CatalogTypes.Where(item =>
        (category == 0 || IsContainer(item.Type) == (category == 2)) &&
        (string.IsNullOrWhiteSpace(query) || $"{item.DisplayName} {item.Type} {item.Description}".Contains(query.Trim(), StringComparison.OrdinalIgnoreCase)));

    /// <summary>通过持久化类型键查找定义；未知键返回 null。</summary>
    public static WidgetTypeInfo? Find(string type) =>
        Types.FirstOrDefault(t => t.Type == type);

    /// <summary>返回类型的显示名；未知类型保留其原始键。</summary>
    public static string DisplayNameOf(string type) =>
        Find(type)?.DisplayName ?? type;

    /// <summary>返回类型说明；未知类型返回空字符串。</summary>
    public static string DescriptionOf(string type) =>
        Find(type)?.Description ?? "";

    /// <summary>返回组件字形，未知类型提供通用后备字形。</summary>
    public static string GlyphOf(string type) =>
        Find(type)?.Glyph ?? "\uE0F9";
}
