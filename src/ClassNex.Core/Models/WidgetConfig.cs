using System.Text.Json.Serialization;

namespace ClassNex.Models;

/// <summary>一个桌面组件的持久化实例配置，类型不适用的可选项会被忽略。</summary>
public sealed class WidgetConfig
{
    /// <summary>包括根组件在内的最大嵌套层数。</summary>
    public const int MaxDepth = 12;

    /// <summary>单个布局可包含的组件实例上限。</summary>
    public const int MaxNodes = 4096;

    /// <summary>容器中按显示顺序保存的组件；普通组件的旧配置不会新增此字段。</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public List<WidgetConfig>? Children { get; set; }

    /// <summary>轮播和滚动专用参数；未设置时使用容器默认值。</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public WidgetPlayback? Playback { get; set; }

    /// <summary>用户明确导入的气象观测，始终保留来源和观测时间。</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public WidgetWeatherReport? Weather { get; set; }

    /// <summary>复制一份独立的组件及其子树，拒绝循环和过大的布局。</summary>
    public WidgetConfig Copy() => CopyLayout([this])[0];

    /// <summary>按实例查找从根到当前组件的路径；布局已替换时返回空路径。</summary>
    public static WidgetConfig[] PathTo(IEnumerable<WidgetConfig> roots, WidgetConfig item)
    {
        var trail = new List<WidgetConfig>();
        var visited = new HashSet<WidgetConfig>();
        bool Find(IEnumerable<WidgetConfig> list)
        {
            foreach (var node in list)
            {
                if (!AcceptNode(node, trail.Count + 1, visited)) continue;
                trail.Add(node);
                if (node == item || node.Children is { Count: > 0 } children && Find(children)) return true;
                trail.RemoveAt(trail.Count - 1);
            }
            return false;
        }
        return Find(roots) ? trail.ToArray() : [];
    }

    /// <summary>复制整套布局；每个实例只能在树中出现一次。</summary>
    public static List<WidgetConfig> CopyLayout(IEnumerable<WidgetConfig> widgets)
    {
        ArgumentNullException.ThrowIfNull(widgets);
        var seen = new HashSet<WidgetConfig>();
        return CopyList(widgets, 1);

        List<WidgetConfig> CopyList(IEnumerable<WidgetConfig> nodes, int depth)
        {
            var copies = new List<WidgetConfig>();
            foreach (var source in nodes)
            {
                if (!AcceptNode(source, depth, seen))
                    throw new InvalidDataException("组件布局无效：组件为空、重复或超过允许的数量、嵌套层数。");
                var copy = (WidgetConfig)source.MemberwiseClone();
                if (source.Presentation is { } style) copy.Presentation = style with { Margin = style.Margin?.ToArray() };
                copy.Children = source.Children is { } children ? CopyList(children, depth + 1) : null;
                copies.Add(copy);
            }
            return copies;
        }
    }

    /// <summary>检查整个布局是否是具名、无环、在实例与深度限制内的树。</summary>
    public static bool IsValidLayout(IReadOnlyList<WidgetConfig> widgets) => TryGetLayoutSize(widgets, out _);

    internal static bool TryGetLayoutSize(IReadOnlyList<WidgetConfig> widgets, out int count)
    {
        var seen = new HashSet<WidgetConfig>();
        var valid = widgets != null && Check(widgets, 1);
        count = seen.Count;
        return valid;

        bool Check(IReadOnlyList<WidgetConfig> list, int depth)
        {
            foreach (var node in list)
                if (!AcceptNode(node, depth, seen) || node.Children is { } children && !Check(children, depth + 1)) return false;
            return true;
        }
    }

    private static bool AcceptNode(WidgetConfig? node, int depth, HashSet<WidgetConfig> seen) =>
        node != null && !string.IsNullOrWhiteSpace(node.Type) && depth <= MaxDepth && seen.Count < MaxNodes && seen.Add(node);

    /// <summary>组件注册表中的稳定类型键，如 schedule。</summary>
    public string Type { get; set; } = "";

    /// <summary>关闭后保留该实例及参数，但不在浮窗中显示。</summary>
    public bool IsEnabled { get; set; } = true;

    /// <summary>将已启用的实例限制在指定课堂时段；旧配置默认始终显示。</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public WidgetDisplayWhen DisplayWhen { get; set; }

    /// <summary>在当前桌面布局中的顺序。</summary>
    public int Order { get; set; }

    /// <summary>从零开始的桌面行号；旧版单行配置默认为第一行。</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public int Row { get; set; }

    /// <summary>先按行、再按行内顺序枚举，不改变原有实例。</summary>
    public static IOrderedEnumerable<WidgetConfig> InDisplayOrder(IEnumerable<WidgetConfig> widgets) =>
        widgets.OrderBy(w => w.Row).ThenBy(w => w.Order);

    /// <summary>将一个实例放到已有行的末尾，传入空行号则在最后新建一行。返回新的显示序号，目标已失效时返回 -1。</summary>
    public static int MoveToRowEnd(List<WidgetConfig> widgets, WidgetConfig instance, int? destination)
    {
        if (!widgets.Contains(instance) || destination is int id && !widgets.Any(w => w.Row == id)) return -1;
        var ordered = InDisplayOrder(widgets).ToList();
        if (destination == instance.Row || destination is null && ordered[^1] == instance && ordered.Count(w => w.Row == instance.Row) == 1)
            return ordered.IndexOf(instance);
        if (destination is null && ordered[^1].Row == int.MaxValue)
        {
            var rows = ordered.GroupBy(w => w.Row).ToArray();
            for (var r = 0; r < rows.Length; r++) foreach (var w in rows[r]) w.Row = r;
        }
        var row = destination ?? (ordered[^1].Row + 1);
        ordered.Remove(instance);
        var at = ordered.FindLastIndex(w => w.Row <= row) + 1;
        instance.Row = row;
        ordered.Insert(at, instance);
        for (var i = 0; i < ordered.Count; i++) ordered[i].Order = i;
        widgets.Clear(); widgets.AddRange(ordered);
        return at;
    }

    /// <summary>仅应用于该组件内容的字号倍率。</summary>
    public double FontScale { get; set; } = 1.0;

    /// <summary>此实例单独指定的布局与底色；普通组件无需创建外观配置。</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public WidgetPresentation? Presentation { get; set; }

    /// <summary>文本组件的内容模板，可包含课程或日期占位符。</summary>
    public string? Text { get; set; } = string.Empty;

    /// <summary>是否覆盖组件的默认文字颜色。</summary>
    public bool UseCustomFontColor { get; set; }

    /// <summary>启用自定义文字颜色时使用的颜色字符串。</summary>
    public string? FontColor { get; set; }

    /// <summary>是否在时钟中显示秒。</summary>
    public bool ShowSeconds { get; set; }

    /// <summary>保留旧文件中的实时显示偏好；当前时钟直接使用本地时刻。</summary>
    public bool ShowRealTime { get; set; } = true;

    /// <summary>是否让时钟中的分隔符闪动。</summary>
    public bool FlashTimeSeparator { get; set; }

    /// <summary>是否弱化已结束课程的视觉权重。</summary>
    public bool FadeCompletedClasses { get; set; } = true;

    /// <summary>调节课表中相邻科目间距的倍率。</summary>
    public double ScheduleSpacing { get; set; } = 1.0;

    /// <summary>是否显示接下来的课程。</summary>
    public bool ShowNextClass { get; set; } = true;

    /// <summary>自定义倒计时目标名称。</summary>
    public string? CountdownName { get; set; }

    /// <summary>倒计时的目标时间，包含时区偏移。</summary>
    public DateTimeOffset? CountdownTarget { get; set; }

    /// <summary>倒计时组件是否使用强调色。</summary>
    public bool UseCountdownAccent { get; set; } = true;

    /// <summary>上课时只显示正在进行的课程。</summary>
    public bool ShowCurrentLessonOnlyOnClass { get; set; }
    /// <summary>在课表组件中隐藏已经结束的课程。</summary>
    public bool HideFinishedClass { get; set; }
    /// <summary>启用剩余时间胶囊的提前秒数，0 表示不显示胶囊。</summary>
    public int CountdownSeconds { get; set; } = 60;
    /// <summary>课表组件是否显示当前时间点的倒计时文字。</summary>
    public bool ShowTimeDetails { get; set; } = true;
    /// <summary>附加信息：起止时刻、已过/时长、剩余/时长、进度、剩余、精确倒计时。旧布局保留精确倒计时。</summary>
    public int ExtraInfoType { get; set; } = 5;
    /// <summary>剩余不足此秒数时将分钟显示切换成秒。</summary>
    public int ExtraInfo4ShowSecondsSeconds { get; set; }
    /// <summary>独立控制结束倒计时；旧布局未配置时沿用附加信息开关。</summary>
    public bool? IsCountdownEnabled { get; set; }
    /// <summary>使用提前时长作为倒计时上限，不显示实时秒数。</summary>
    public bool IsNonExactCountdownEnabled { get; set; }
    /// <summary>对比基础课表标出临时换课的科目。</summary>
    public bool HighlightChangedClass { get; set; }
    /// <summary>没有可显示的课程时使用自定义提示。</summary>
    public bool ShowPlaceholderOnEmptyClassPlan { get; set; } = true;
    /// <summary>当天未安排课程时的提示。</summary>
    public string PlaceholderTextNoClass { get; set; } = "今天没有课程";
    /// <summary>当天课程已全部隐藏时的提示。</summary>
    public string PlaceholderTextAllClassEnded { get; set; } = "今日课程已全部结束。";
    /// <summary>明日课表：不显示、放学后、总是、当前无展示课程时。</summary>
    public int TomorrowScheduleShowMode { get; set; }
    /// <summary>直接显示导入的静态文本，不展开 ClassNEX 占位符。</summary>
    public bool ImportedLiteralText { get; set; }
}

/// <summary>浮窗相对于原屏幕工作区的锚点（上/下各左中右）以及物理像素偏移。</summary>
public sealed record ImportedDockPosition(int Anchor, int OffsetX, int OffsetY, int MonitorIndex);

/// <summary>轮播的循环／随机／往复模式和间隔，以及滚动容器的速度与停顿。</summary>
public sealed record WidgetPlayback
{
    /// <summary>轮换间隔，单位为秒。</summary>
    public double SlideSeconds { get; init; } = 15;
    /// <summary>0 循环、1 随机、2 往复。</summary>
    public int SlideMode { get; init; }
    /// <summary>启用轮换时的垂直转场；仍尊重系统动画设置。</summary>
    public bool SlideAnimation { get; init; }
    /// <summary>滚动速度，单位为逻辑像素每秒。</summary>
    public double ScrollSpeed { get; init; } = 40;
    /// <summary>每轮滚动停留的秒数，0 表示不停留。</summary>
    public double ScrollPause { get; init; } = 10;
    /// <summary>每轮停住的位置，单位为逻辑像素。</summary>
    public double ScrollPauseOffset { get; init; }
}
