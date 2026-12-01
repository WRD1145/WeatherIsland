using System.Text.Json.Serialization;

namespace ClassIslandWeather.Models;

/// <summary>
/// 支持的天气数据提供商。
/// </summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum WeatherProviderKind
{
    /// <summary>和风天气。</summary>
    QWeather,

    /// <summary>高德天气。</summary>
    Amap,

    /// <summary>心知天气。</summary>
    Seniverse,

    /// <summary>OpenWeather。</summary>
    OpenWeather,

    /// <summary>AccuWeather。</summary>
    AccuWeather,

    /// <summary>Visual Crossing。</summary>
    VisualCrossing,

    /// <summary>Open-Meteo（无需 API Key）。</summary>
    OpenMeteo,

    /// <summary>WeatherAPI.com。</summary>
    WeatherApi
}

/// <summary>
/// 提供商可提供的数据能力。
/// </summary>
[Flags]
public enum WeatherDataCapability
{
    None = 0,
    Current = 1 << 0,
    Daily = 1 << 1,
    Hourly = 1 << 2,
    Alerts = 1 << 3,
    Minutely = 1 << 4,
    AirQuality = 1 << 5,
    Astronomy = 1 << 6
}

/// <summary>
/// 提供商的静态元数据与能力描述。
/// </summary>
public sealed class WeatherProviderInfo
{
    public WeatherProviderKind Kind { get; init; }

    public string Name { get; init; } = string.Empty;

    public string Description { get; init; } = string.Empty;

    public WeatherDataCapability Capabilities { get; init; }

    public bool SupportsCitySearch { get; init; }

    public bool SupportsJwt { get; init; }

    public bool RequiresApiKey { get; init; } = true;

    /// <summary>无认证连通性测试使用的根地址。</summary>
    public string ProbeUrl { get; init; } = string.Empty;

    public string CapabilityText => WeatherProviderCatalog.GetCapabilityText(Capabilities);
}

public static class WeatherProviderCatalog
{
    public static IReadOnlyList<WeatherProviderInfo> All { get; } = new[]
    {
        new WeatherProviderInfo
        {
            Kind = WeatherProviderKind.Amap,
            Name = "高德天气",
            Description = "免费、稳定、极简，适合天气预报基础需求。",
            Capabilities = WeatherDataCapability.Current | WeatherDataCapability.Daily,
            SupportsCitySearch = true,
            ProbeUrl = "https://restapi.amap.com/"
        },
        new WeatherProviderInfo
        {
            Kind = WeatherProviderKind.Seniverse,
            Name = "心知天气",
            Description = "免费、轻便、专业，适合天气预报的初级需求。",
            Capabilities = WeatherDataCapability.Current | WeatherDataCapability.Daily,
            SupportsCitySearch = false,
            ProbeUrl = "https://api.seniverse.com/"
        },
        new WeatherProviderInfo
        {
            Kind = WeatherProviderKind.QWeather,
            Name = "和风天气",
            Description = "免费和付费同权限，非商业无限免费，含空气质量、天文气象。",
            Capabilities = WeatherDataCapability.Current | WeatherDataCapability.Daily |
                           WeatherDataCapability.Alerts | WeatherDataCapability.Minutely |
                           WeatherDataCapability.AirQuality,
            SupportsCitySearch = true,
            SupportsJwt = true,
            ProbeUrl = "https://devapi.qweather.com/"
        },
        new WeatherProviderInfo
        {
            Kind = WeatherProviderKind.OpenWeather,
            Name = "OpenWeather",
            Description = "免费 100 万次/月，分钟级实时预报，天气云图。",
            Capabilities = WeatherDataCapability.Current | WeatherDataCapability.Daily |
                           WeatherDataCapability.Hourly | WeatherDataCapability.Alerts |
                           WeatherDataCapability.Minutely | WeatherDataCapability.AirQuality,
            SupportsCitySearch = true,
            ProbeUrl = "https://api.openweathermap.org/"
        },
        new WeatherProviderInfo
        {
            Kind = WeatherProviderKind.AccuWeather,
            Name = "AccuWeather",
            Description = "全球最大的气象数据服务商，历史悠久，数据精准。",
            Capabilities = WeatherDataCapability.Current | WeatherDataCapability.Daily |
                           WeatherDataCapability.Hourly | WeatherDataCapability.Alerts,
            SupportsCitySearch = false,
            ProbeUrl = "https://dataservice.accuweather.com/"
        },
        new WeatherProviderInfo
        {
            Kind = WeatherProviderKind.VisualCrossing,
            Name = "Visual Crossing",
            Description = "非开发者使用友好，50 年历史气象数据免费调用。",
            Capabilities = WeatherDataCapability.Current | WeatherDataCapability.Daily |
                           WeatherDataCapability.Hourly | WeatherDataCapability.Alerts,
            SupportsCitySearch = false,
            ProbeUrl = "https://weather.visualcrossing.com/"
        },
        new WeatherProviderInfo
        {
            Kind = WeatherProviderKind.WeatherApi,
            Name = "WeatherAPI.com",
            Description = "一个 Key 覆盖实时、预报、预警、天文与空气质量，适合作为和风天气的备用数据源。",
            Capabilities = WeatherDataCapability.Current | WeatherDataCapability.Daily |
                           WeatherDataCapability.Hourly | WeatherDataCapability.Alerts |
                           WeatherDataCapability.AirQuality | WeatherDataCapability.Astronomy,
            SupportsCitySearch = true,
            ProbeUrl = "https://api.weatherapi.com/"
        },
        new WeatherProviderInfo
        {
            Kind = WeatherProviderKind.OpenMeteo,
            Name = "Open-Meteo",
            Description = "免费、无需 API Key，可提供实时、预报、逐小时与空气质量数据。",
            Capabilities = WeatherDataCapability.Current | WeatherDataCapability.Daily |
                           WeatherDataCapability.Hourly | WeatherDataCapability.AirQuality,
            SupportsCitySearch = true,
            RequiresApiKey = false,
            ProbeUrl = "https://api.open-meteo.com/"
        }
    };

    public static WeatherProviderInfo Get(WeatherProviderKind kind) =>
        All.FirstOrDefault(x => x.Kind == kind) ?? All[2];

    public static bool Supports(WeatherProviderKind kind, WeatherDataCapability capability) =>
        Get(kind).Capabilities.HasFlag(capability);

    public static string GetCapabilityText(WeatherDataCapability capabilities)
    {
        var names = new List<string>();
        if (capabilities.HasFlag(WeatherDataCapability.Current)) names.Add("实时天气");
        if (capabilities.HasFlag(WeatherDataCapability.Daily)) names.Add("每日预报");
        if (capabilities.HasFlag(WeatherDataCapability.Hourly)) names.Add("逐小时预报");
        if (capabilities.HasFlag(WeatherDataCapability.Alerts)) names.Add("气象预警");
        if (capabilities.HasFlag(WeatherDataCapability.Minutely)) names.Add("分钟级降水");
        if (capabilities.HasFlag(WeatherDataCapability.AirQuality)) names.Add("空气质量");
        if (capabilities.HasFlag(WeatherDataCapability.Astronomy)) names.Add("天文气象");
        return names.Count == 0 ? "基础天气" : string.Join("、", names);
    }
}
