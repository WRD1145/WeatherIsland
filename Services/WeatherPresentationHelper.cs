using System.Globalization;
using Avalonia.Controls.Templates;
using Avalonia.Media;
using ClassIsland.Core.Abstractions.Services;
using ClassIsland.Shared;
using ClassIslandWeather.Models;

namespace ClassIslandWeather.Services;

/// <summary>
/// 天气图标包选项。
/// </summary>
public sealed class WeatherIconPackOption
{
    public string Id { get; init; } = string.Empty;

    public string Name { get; init; } = string.Empty;
}

/// <summary>
/// 预警信号在主界面组件上的展示项。
/// </summary>
public sealed class WeatherAlertChipItem
{
    public string Title { get; init; } = string.Empty;

    public string ShortText { get; init; } = string.Empty;

    public string Description { get; init; } = string.Empty;

    /// <summary>QWeather Icons 字体中的预警图标字形。</summary>
    public string IconGlyph { get; init; } = string.Empty;

    public bool ShowText { get; init; }

    public IBrush BadgeBrush { get; init; } = Brushes.DarkOrange;
}

/// <summary>
/// 天气数据的文本格式化与映射逻辑，不依赖 UI，便于复用和测试。
/// </summary>
public static class WeatherPresentationHelper
{
    public const string IconPackLucide = "classisland.weatherIcons.lucide";
    public const string IconPackFluentDesign = "classisland.weatherIcons.fluentDesign";
    public const string IconPackSfSymbols = "classisland.weatherIcons.sfSymbols";
    public const string IconPackSimpleText = "classisland.weatherIcons.simpleText";

    public static IReadOnlyList<WeatherIconPackOption> IconPackOptions { get; } = new[]
    {
        new WeatherIconPackOption { Id = IconPackLucide, Name = "Lucide" },
        new WeatherIconPackOption { Id = IconPackFluentDesign, Name = "Fluent Design" },
        new WeatherIconPackOption { Id = IconPackSfSymbols, Name = "SF Symbols" },
        new WeatherIconPackOption { Id = IconPackSimpleText, Name = "纯文本" }
    };

    public static bool IsSimpleTextIconPack(string? iconPackId) =>
        string.Equals(iconPackId, IconPackSimpleText, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// 按图标集 ID 获取 ClassIsland 注册的天气图标模板；若选择「纯文本」则返回 null，由界面直接显示天气文字。
    /// </summary>
    public static IDataTemplate? ResolveWeatherIconTemplate(string? iconPackId)
    {
        if (IsSimpleTextIconPack(iconPackId))
            return null;

        var targetId = string.IsNullOrWhiteSpace(iconPackId) ? IconPackLucide : iconPackId;
        try
        {
            var registered = IWeatherService.RegisteredTemplates;
            if (registered is { Count: > 0 })
            {
                var matched = registered.FirstOrDefault(x =>
                    string.Equals(x.Id, targetId, StringComparison.OrdinalIgnoreCase));
                if (matched?.Template is not null)
                    return matched.Template;

                var fallback = registered.FirstOrDefault(x =>
                    !string.Equals(x.Id, IconPackSimpleText, StringComparison.OrdinalIgnoreCase));
                if (fallback?.Template is not null)
                    return fallback.Template;
            }

            return IAppHost.TryGetService<IWeatherService>()?.SelectedWeatherIconTemplate;
        }
        catch
        {
            return null;
        }
    }

    public static string FormatValue(ValueUnit? value) =>
        value?.Value is double number
            ? number.ToString("0.#", CultureInfo.CurrentCulture) + value.Unit
            : "--";

    public static string FormatNumberOnly(ValueUnit? value) =>
        value?.Value is double number
            ? number.ToString("0.#", CultureInfo.CurrentCulture)
            : "--";

    public static string FormatUnitOnly(ValueUnit? value, string fallback = "") =>
        !string.IsNullOrWhiteSpace(value?.Unit) ? value!.Unit! : fallback;

    /// <summary>
    /// 将和风天气的天气名称或代码映射为 ClassIsland 内置天气图标包使用的天气代码（小米天气编码）。
    /// </summary>
    public static string MapToXiaomiWeatherCode(WeatherCondition? condition)
    {
        var text = condition?.Text?.Trim() ?? string.Empty;
        if (string.IsNullOrEmpty(text))
            return "99";

        try
        {
            var weatherService = IAppHost.TryGetService<IWeatherService>();
            if (weatherService?.WeatherStatusList is { Count: > 0 } list)
            {
                var exact = list.FirstOrDefault(x => string.Equals(x.Weather, text, StringComparison.Ordinal));
                if (exact is not null)
                    return exact.Code.ToString(CultureInfo.InvariantCulture);
            }
        }
        catch
        {
            // 测试环境未初始化 IAppHost 时走下方静态映射表。
        }

        return text switch
        {
            "晴" => "0",
            "多云" or "少云" or "晴间多云" => "1",
            "阴" => "2",
            "阵雨" or "强阵雨" => "3",
            "雷阵雨" or "强雷阵雨" => "4",
            "雷阵雨伴有冰雹" or "雷阵雨并伴有冰雹" or "冰雹" => "5",
            "雨夹雪" or "雨雪天气" or "阵雨夹雪" => "6",
            "小雨" or "毛毛雨/细雨" or "细雨" => "7",
            "中雨" => "8",
            "大雨" => "9",
            "暴雨" => "10",
            "大暴雨" => "11",
            "特大暴雨" => "12",
            "阵雪" => "13",
            "小雪" => "14",
            "中雪" => "15",
            "大雪" => "16",
            "暴雪" => "17",
            "雾" or "浓雾" or "强浓雾" or "大雾" or "特强浓雾" => "18",
            "冻雨" => "19",
            "沙尘暴" => "20",
            "小到中雨" or "小雨-中雨" => "21",
            "中到大雨" or "中雨-大雨" => "22",
            "大到暴雨" or "大雨-暴雨" => "23",
            "暴雨到大暴雨" or "暴雨-大暴雨" => "24",
            "大暴雨到特大暴雨" or "大暴雨-特大暴雨" => "25",
            "小到中雪" or "小雪-中雪" => "26",
            "中到大雪" or "中雪-大雪" => "27",
            "大到暴雪" or "大雪-暴雪" => "28",
            "浮尘" => "29",
            "扬沙" => "30",
            "强沙尘暴" => "31",
            "飑" => "32",
            "龙卷风" => "33",
            "弱高吹雪" => "34",
            "轻雾" or "薄雾" => "35",
            "霾" or "中度霾" or "重度霾" or "严重霾" => "53",
            "雨" => "301",
            "雪" => "302",
            _ when text.Contains("雷") => "4",
            _ when text.Contains("雨") && text.Contains("雪") => "6",
            _ when text.Contains("雨") => "301",
            _ when text.Contains("雪") => "302",
            _ when text.Contains("雾") => "18",
            _ when text.Contains("霾") => "53",
            _ when text.Contains("沙") || text.Contains("尘") => "29",
            _ when text.Contains("云") => "1",
            _ when text.Contains("晴") => "0",
            _ => "99"
        };
    }

    public static IEnumerable<string> BuildForecastLines(WeatherSnapshot snapshot)
    {
        foreach (var day in snapshot.Forecasts?.Take(2) ?? Array.Empty<DailyForecast>())
        {
            var label = day.ForecastStartTime is not null &&
                        DateTimeOffset.TryParse(day.ForecastStartTime, out var startTime)
                ? startTime.ToLocalTime().ToString("MM/dd", CultureInfo.CurrentCulture)
                : "预报";
            var condition = day.Daytime?.Condition?.Text ?? day.Nighttime?.Condition?.Text ?? "--";
            var high = FormatValue(day.TemperatureMax);
            var low = FormatValue(day.TemperatureMin);
            yield return $"{label} {condition} {low}~{high}";
        }
    }

    /// <summary>
    /// 预警的四个方面颜色档位。
    /// </summary>
    public enum AlertSeverityTier
    {
        Unknown,
        Blue,
        Yellow,
        Orange,
        Red
    }

    /// <summary>
    /// 解析以换行、逗号或分号分隔的预警屏蔽关键词。
    /// </summary>
    public static IReadOnlyList<string> ParseAlertKeywords(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
            return Array.Empty<string>();

        return raw
            .Split(new[] { '\r', '\n', ';', '；', ',', '，', '|' },
                StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Where(x => !string.IsNullOrWhiteSpace(x))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    public static AlertSeverityTier GetAlertTier(WeatherAlert alert)
    {
        var color = alert.Color?.Code?.Trim().ToLowerInvariant();
        var tier = MapAlertTier(color);
        if (tier != AlertSeverityTier.Unknown)
            return tier;

        var severity = alert.Severity?.Trim().ToLowerInvariant();
        tier = MapAlertTier(severity);
        if (tier != AlertSeverityTier.Unknown)
            return tier;

        // 部分接口可能在标题或类型名称中直接带“蓝色/黄色/橙色/红色预警”。
        var text = $"{alert.Headline} {alert.EventType?.Name}";
        if (text.Contains("红色", StringComparison.Ordinal)) return AlertSeverityTier.Red;
        if (text.Contains("橙色", StringComparison.Ordinal)) return AlertSeverityTier.Orange;
        if (text.Contains("黄色", StringComparison.Ordinal)) return AlertSeverityTier.Yellow;
        if (text.Contains("蓝色", StringComparison.Ordinal)) return AlertSeverityTier.Blue;
        return AlertSeverityTier.Unknown;
    }

    private static AlertSeverityTier MapAlertTier(string? value) => value switch
    {
        "blue" or "蓝色" or "minor" => AlertSeverityTier.Blue,
        "yellow" or "黄色" or "moderate" => AlertSeverityTier.Yellow,
        "orange" or "橙色" or "severe" => AlertSeverityTier.Orange,
        "red" or "红色" or "extreme" => AlertSeverityTier.Red,
        _ => AlertSeverityTier.Unknown
    };

    /// <summary>
    /// 判断某条预警是否应被插件设置屏蔽。
    /// </summary>
    public static bool IsAlertBlocked(WeatherAlert alert, PluginSettings? settings)
    {
        if (settings is null)
            return false;

        var blockedByTier = GetAlertTier(alert) switch
        {
            AlertSeverityTier.Blue => settings.BlockBlueAlerts,
            AlertSeverityTier.Yellow => settings.BlockYellowAlerts,
            AlertSeverityTier.Orange => settings.BlockOrangeAlerts,
            AlertSeverityTier.Red => settings.BlockRedAlerts,
            _ => false
        };
        if (blockedByTier)
            return true;

        var keywords = ParseAlertKeywords(settings.BlockedAlertKeywords);
        if (keywords.Count == 0)
            return false;

        var text = string.Join('\n', new[]
        {
            alert.Headline,
            alert.Description,
            alert.EventType?.Name,
            alert.EventType?.Code,
            alert.SenderName,
            alert.Id
        }.Where(x => !string.IsNullOrWhiteSpace(x)));

        return keywords.Any(keyword => text.Contains(keyword, StringComparison.OrdinalIgnoreCase));
    }

    public static IReadOnlyList<WeatherAlert> FilterAlerts(
        IEnumerable<WeatherAlert>? alerts,
        PluginSettings? settings)
    {
        if (alerts is null)
            return Array.Empty<WeatherAlert>();

        return alerts.Where(alert => !IsAlertBlocked(alert, settings)).ToList();
    }

    /// <summary>
    /// 获取某条预警对应的 QWeather Icons 图标字形。
    /// </summary>
    public static string GetAlertIconGlyph(WeatherAlert alert) =>
        QWeatherAlertIcons.GetGlyph(
            !string.IsNullOrWhiteSpace(alert.Icon) ? alert.Icon : alert.EventType?.Code);

    /// <summary>
    /// 生成预警胶囊列表（仿 ClassIsland 内置天气简报组件）。
    /// </summary>
    public static IReadOnlyList<WeatherAlertChipItem> BuildAlertChips(
        WeatherSnapshot snapshot,
        WeatherComponentSettings? settings,
        PluginSettings? pluginSettings = null)
    {
        if (settings is null || !settings.ShowWarningSignals)
            return Array.Empty<WeatherAlertChipItem>();

        var alerts = FilterAlerts(snapshot.Alerts, pluginSettings);
        if (alerts.Count == 0)
            return Array.Empty<WeatherAlertChipItem>();

        var result = new List<WeatherAlertChipItem>(alerts.Count);
        foreach (var alert in alerts)
        {
            var shortName = alert.EventType?.Name ?? alert.Headline ?? "气象预警";
            var showText = settings.WarningTextMode switch
            {
                WarningTextDisplayMode.Never => false,
                WarningTextDisplayMode.OnlyWithoutIcon when !string.IsNullOrWhiteSpace(alert.Icon) => false,
                _ => true
            };

            var brush = GetAlertTier(alert) switch
            {
                AlertSeverityTier.Red => Brush.Parse("#D32F2F"),
                AlertSeverityTier.Orange => Brush.Parse("#F57C00"),
                AlertSeverityTier.Yellow => Brush.Parse("#FBC02D"),
                AlertSeverityTier.Blue => Brush.Parse("#1976D2"),
                _ => Brush.Parse("#F57C00")
            };

            result.Add(new WeatherAlertChipItem
            {
                Title = alert.Headline ?? shortName,
                ShortText = shortName,
                Description = alert.Description ?? string.Empty,
                IconGlyph = GetAlertIconGlyph(alert),
                ShowText = showText,
                BadgeBrush = brush
            });
        }

        return result;
    }

    /// <summary>
    /// 生成预警文字（保留兼容测试与摘要显示）。
    /// </summary>
    public static string BuildWarningText(
        WeatherSnapshot snapshot,
        WeatherComponentSettings? settings,
        PluginSettings? pluginSettings = null)
    {
        if (settings is null || !settings.ShowWarningSignals)
            return string.Empty;

        var alerts = FilterAlerts(snapshot.Alerts, pluginSettings);
        if (alerts.Count == 0)
            return string.Empty;

        var alert = alerts[0];
        var name = alert.EventType?.Name ?? alert.Headline ?? "天气预警";
        var text = settings.WarningTextMode switch
        {
            WarningTextDisplayMode.Never => "⚠",
            WarningTextDisplayMode.OnlyWithoutIcon when !string.IsNullOrWhiteSpace(alert.Icon) => "⚠",
            _ => $"⚠ {alert.Headline ?? name}"
        };
        if (alerts.Count > 1)
            text += $"（共 {alerts.Count} 条）";
        return text;
    }

    /// <summary>
    /// 计算降水剩余或即将到来的分钟数（正数代表即将到来，负数代表剩余时间，0 代表无降水）。
    /// 与 ClassIsland 内置 MinutesToApproxTimeConverter 约定完全一致。
    /// </summary>
    public static int CalculateRainRemainingMinutes(WeatherSnapshot snapshot)
    {
        var items = snapshot.Minutely?.Minutely;
        if (items is null || items.Count == 0)
            return 0;

        var first = -1;
        var last = -1;
        for (var i = 0; i < items.Count; i++)
        {
            if (!double.TryParse(items[i].Precip, NumberStyles.Float, CultureInfo.InvariantCulture, out var value) ||
                value <= 0)
                continue;
            if (first < 0)
                first = i;
            last = i;
        }

        if (first < 0)
            return 0;

        var ongoing = first == 0;
        var minutes = ongoing ? (last + 1) * 5 : first * 5;
        return ongoing ? -minutes : minutes;
    }

    /// <summary>
    /// 仿 ClassIsland 内置天气简报组件的降水胶囊简短文本（如 15min、-15min、~1.5h、~-1.5h）。
    /// </summary>
    public static string FormatRainCapsuleText(int rainMinutes, bool fuzzy)
    {
        if (rainMinutes == 0)
            return string.Empty;

        if (!fuzzy)
            return $"{rainMinutes.ToString(CultureInfo.InvariantCulture)}min";

        var isNegative = rainMinutes < 0;
        var absMinutes = Math.Abs(rainMinutes);
        if (absMinutes >= 60)
        {
            var hours = absMinutes / 60.0;
            var rounded = Math.Round(hours * 2.0, MidpointRounding.AwayFromZero) / 2.0;
            var text = Math.Abs(rounded % 1.0) < 1e-9
                ? ((int)rounded).ToString(CultureInfo.InvariantCulture)
                : rounded.ToString("0.0", CultureInfo.InvariantCulture);
            return (isNegative ? "~-" : "~") + text + "h";
        }

        return (isNegative ? "-" : string.Empty) + absMinutes.ToString(CultureInfo.InvariantCulture) + "min";
    }

    /// <summary>
    /// 根据分钟级降水数据生成倒计时提示。正数表示即将开始，负数表示剩余时间。
    /// </summary>
    public static string BuildPrecipitationText(WeatherSnapshot snapshot, WeatherComponentSettings? settings)
    {
        if (settings is null || !settings.ShowPrecipitationHint)
            return string.Empty;

        var signed = CalculateRainRemainingMinutes(snapshot);
        if (signed == 0)
            return string.Empty;

        var ongoing = signed < 0;
        var minutes = Math.Abs(signed);
        if (settings.BlurLongRainCountdown && minutes > 60)
            minutes = (int)Math.Round(minutes / 30.0) * 30;

        var duration = minutes >= 60 && settings.BlurLongRainCountdown
            ? $"{(minutes / 60.0):0.#} 小时"
            : $"{minutes} 分钟";
        return ongoing
            ? $"降水约 {duration}后结束（-{minutes}）"
            : $"降水约 {duration}后开始（+{minutes}）";
    }
}
