namespace ClassNex.Models;

/// <summary>组件实例的可选外观。未设置的值沿用组件自己的布局与调色板；尺寸单位为未缩放的 DIP。</summary>
/// <param name="Width">固定宽度，优先于最小和最大宽度。</param>
/// <param name="MinWidth">最小宽度。</param>
/// <param name="MaxWidth">最大宽度。</param>
/// <param name="Alignment">内容的水平对齐：left、center、right 或 stretch。</param>
/// <param name="Margin">左、上、右、下四边间距。</param>
/// <param name="Background">本组件的背景颜色（ARGB）。</param>
/// <param name="BackgroundOpacity">仅应用于背景的不透明度。</param>
/// <param name="CornerRadius">背景圆角半径。</param>
/// <param name="Opacity">整个组件的不透明度。</param>
public sealed record WidgetPresentation(double? Width = null, double? MinWidth = null, double? MaxWidth = null,
    string? Alignment = null, double[]? Margin = null, string? Background = null, double? BackgroundOpacity = null,
    double? CornerRadius = null, double Opacity = 1)
{
    /// <summary>临时关闭底色时仍保留颜色、透明度和圆角。</summary>
    public bool BackgroundEnabled { get; init; } = true;
    /// <summary>独立控制背景透明度；旧方案未设置时沿用原有背景开关。</summary>
    public bool? BackgroundOpacityEnabled { get; init; }
    /// <summary>当前生效的透明度；未覆盖时沿用课堂底色的透明度。</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public double? EffectiveBackgroundOpacity => (BackgroundOpacityEnabled ?? BackgroundEnabled) ? BackgroundOpacity : null;
    /// <summary>覆盖全局字体的组件级参数。</summary>
    public ClassroomFont? Font { get; init; }
    /// <summary>匹配时隐藏，Always 表示不使用隐藏规则。</summary>
    public WidgetDisplayWhen HideWhen { get; init; }
    /// <summary>暂停隐藏时保留匹配条件，便于恢复。</summary>
    public bool HideRuleEnabled { get; init; } = true;
}

/// <summary>课堂字号层级，未指定的字段继承全局样式。</summary>
/// <param name="Family">已安装的字体名称。</param>
/// <param name="Weight">可选字重，默认保留组件自带字重。</param>
/// <param name="Secondary">次要信息字号。</param>
/// <param name="Body">正文字号。</param>
/// <param name="Emphasis">强调字号。</param>
/// <param name="Large">大号数字字号。</param>
public sealed record ClassroomFont(string? Family = null, int? Weight = null, int? Secondary = null,
    int? Body = null, int? Emphasis = null, int? Large = null);
