using ClassNex.Models;

namespace ClassNex.Services;

/// <summary>维护当前桌面组件布局及其持久化顺序，不创建具体 UI 控件。</summary>
public interface IWidgetService
{
    /// <summary>当前布局中的实例，包括已停用的组件。</summary>
    IReadOnlyList<WidgetConfig> Widgets { get; }

    /// <summary>可以通过组件库添加的类型元数据。</summary>
    IReadOnlyList<WidgetTypeInfo> AvailableTypes { get; }

    /// <summary>当前布局中是否已有使用此类型键的实例。</summary>
    bool Contains(string type);

    /// <summary>组件配置已提交给设置存储后触发。</summary>
    event Action? Changed;

    /// <summary>以默认参数追加启用的实例，并返回其可编辑配置。</summary>
    WidgetConfig Add(string type);

    /// <summary>在原组件之后插入独立副本；实例已移除或没有足够空间容纳整棵子树时返回 null。</summary>
    WidgetConfig? Duplicate(WidgetConfig config);

    /// <summary>移除指定实例，并使剩余实例的顺序编号连续。</summary>
    void Remove(WidgetConfig config);

    /// <summary>按相对偏移调整实例顺序，超出范围时不更改布局。</summary>
    void Move(WidgetConfig config, int delta);

    /// <summary>保存对组件参数的直接编辑，并通知订阅者。</summary>
    void Save();

    /// <summary>用默认的日期、时间和课表组件替换现有布局并保存。</summary>
    void ResetToDefault();
}

/// <summary>在当前设置中保存、排序和恢复桌面组件实例。</summary>
public sealed class WidgetService : IWidgetService
{
    private readonly Func<AppSettings> _settings;
    private readonly Action _saveSettings;

    /// <summary>传入当前设置及其持久化回调，不要求具体桌面入口。</summary>
    public WidgetService(Func<AppSettings> settingsAccessor, Action saveSettings)
    {
        _settings = settingsAccessor;
        _saveSettings = saveSettings;
    }

    /// <inheritdoc />
    public IReadOnlyList<WidgetConfig> Widgets => _settings().Widgets;

    /// <inheritdoc />
    public IReadOnlyList<WidgetTypeInfo> AvailableTypes => WidgetRegistry.CatalogTypes;

    /// <inheritdoc />
    public event Action? Changed;

    /// <inheritdoc />
    public bool Contains(string type) =>
        _settings().Widgets.Any(w => w.Type == type);

    /// <inheritdoc />
    public WidgetConfig Add(string type)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(type);
        if (!WidgetConfig.TryGetLayoutSize(Widgets, out var count) || count >= WidgetConfig.MaxNodes)
            throw new InvalidOperationException("组件布局无效或已满，不能添加新实例。");
        var list = InDisplayOrder();
        var config = new WidgetConfig
        {
            Type = type,
            IsEnabled = true,
            Order = list.Count,
            Row = list.LastOrDefault()?.Row ?? 0,
        };

        list.Add(config);
        Reindex();
        Save();
        return config;
    }

    /// <inheritdoc />
    public WidgetConfig? Duplicate(WidgetConfig config)
    {
        if (!WidgetConfig.TryGetLayoutSize(Widgets, out var total) ||
            !WidgetConfig.TryGetLayoutSize([config], out var subtree) || subtree > WidgetConfig.MaxNodes - total) return null;
        if (Siblings(config) is not { } list) return null;
        var index = list.IndexOf(config);
        var copy = config.Copy();
        list.Insert(index + 1, copy);
        Reindex(list);
        Save();
        return copy;
    }

    /// <inheritdoc />
    public void Remove(WidgetConfig config)
    {
        if (Siblings(config) is not { } list || !list.Remove(config)) return;
        Reindex(list);
        Save();
    }

    /// <inheritdoc />
    public void Move(WidgetConfig config, int delta)
    {
        if (Siblings(config) is not { } list) return;
        var index = list.IndexOf(config);
        var target = index + delta;
        if (index < 0 || target < 0 || target >= list.Count)
            return;

        config.Row = list[target].Row;
        list.RemoveAt(index);
        list.Insert(target, config);
        Reindex(list);
        Save();
    }

    /// <inheritdoc />
    public void Save()
    {
        _saveSettings();
        Changed?.Invoke();
    }

    /// <inheritdoc />
    public void ResetToDefault()
    {
        _settings().Widgets = AppSettings.CreateDefaultWidgets();
        Reindex();
        Save();
    }

    private List<WidgetConfig>? Siblings(WidgetConfig config)
    {
        var path = WidgetConfig.PathTo(Widgets, config);
        return path.Length switch { 0 => null, 1 => InDisplayOrder(), _ => path[^2].Children };
    }

    private void Reindex() => Reindex(_settings().Widgets);

    private static void Reindex(List<WidgetConfig> list)
    {
        for (var i = 0; i < list.Count; i++)
            list[i].Order = i;
    }

    private List<WidgetConfig> InDisplayOrder()
    {
        var settings = _settings();
        return settings.Widgets = WidgetConfig.InDisplayOrder(settings.Widgets).ToList();
    }
}
