using ClassNex.Models;

namespace ClassNex.Services;

/// <summary>将组件按拖放前的插槽位置插入根行或容器，保留已有实例身份。</summary>
public static class WidgetDrop
{
    /// <summary>验证来源、层级和容量后才修改布局。parent 为空表示主组件栏。</summary>
    public static bool Place(List<WidgetConfig> roots, WidgetConfig item, WidgetConfig? parent, int index, int row, bool create = false)
    {
        if (!WidgetConfig.TryGetLayoutSize(roots, out var count) || parent != null && !WidgetRegistry.IsContainer(parent.Type)) return false;
        List<WidgetConfig>? source = null;
        int level = parent == null ? 0 : -1;
        void Locate(List<WidgetConfig> list, int depth)
        {
            foreach (var node in list)
            {
                if (node == item) source = list;
                if (node == parent) level = depth;
                if (node.Children is { Count: > 0 } children) Locate(children, depth + 1);
            }
        }
        Locate(roots, 1);
        if (level < 0 || create != (source == null) || create && (count >= WidgetConfig.MaxNodes || item.Children is { Count: > 0 } || !WidgetRegistry.CatalogTypes.Any(t => t.Type == item.Type))) return false;
        bool Fits(WidgetConfig current, int depth) => depth <= WidgetConfig.MaxDepth && current != parent &&
            (current.Children == null || current.Children.All(child => Fits(child, depth + 1)));
        if (!Fits(item, level + 1)) return false;
        var destination = parent == null ? roots : parent.Children ?? [];
        if (index < 0 || index > destination.Count) return false;
        if (source == destination && destination.IndexOf(item) < index) index--;
        if (source != null)
        {
            source.Remove(item);
            if (source != destination) Renumber(source);
        }
        if (parent != null) parent.Children = destination;
        item.Row = parent == null ? row : 0;
        destination.Insert(index, item);
        Renumber(destination);
        return true;
    }

    private static void Renumber(List<WidgetConfig> list)
    {
        for (int i = 0; i < list.Count; i++) list[i].Order = i;
    }
}
