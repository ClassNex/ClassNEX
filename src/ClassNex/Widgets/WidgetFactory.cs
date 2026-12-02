using ClassNex.Models;

namespace ClassNex.Widgets;


public static class WidgetFactory
{
    public static WidgetBase? Create(WidgetConfig config) => Build(config, 1);

    internal static WidgetBase? Build(WidgetConfig config, int depth) => depth > WidgetConfig.MaxDepth ? null : config.Type switch
    {
        "date" => new DateWidget { Config = config },
        "clock" => new ClockWidget { Config = config },
        "schedule" => new ScheduleWidget { Config = config },
        "nextclass" => new NextClassWidget { Config = config },
        "countdown" => new CountdownWidget { Config = config },
        "text" => new TextWidget { Config = config },
        "divider" => new DividerWidget { Config = config },
        "weather" => new WeatherWidget { Config = config },
        "group" or "stack" or "carousel" or "scroll" => new ContainerWidget(config.Type, depth) { Config = config },
        _ => null,
    };
}
