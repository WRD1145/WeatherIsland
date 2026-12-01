using System.Text.Json.Serialization;

namespace ClassIslandWeather.Models;

/// <summary>
/// 和风天气响应中的元数据。
/// </summary>
public class WeatherMetadata
{
    [JsonPropertyName("tag")]
    public string? Tag { get; set; }

    [JsonPropertyName("attributions")]
    public List<string>? Attributions { get; set; }
}

/// <summary>
/// 通用数值 + 单位。
/// </summary>
public class ValueUnit
{
    [JsonPropertyName("value")]
    public double? Value { get; set; }

    [JsonPropertyName("unit")]
    public string? Unit { get; set; }

    public override string ToString() => Value is null ? "--" : $"{Value:0.#}{Unit}";
}

/// <summary>
/// 天气现象。
/// </summary>
public class WeatherCondition
{
    [JsonPropertyName("text")]
    public string? Text { get; set; }

    [JsonPropertyName("code")]
    public string? Code { get; set; }
}

/// <summary>
/// 风向、风速。
/// </summary>
public class Wind
{
    [JsonPropertyName("direction")]
    public WindDirection? Direction { get; set; }

    [JsonPropertyName("speed")]
    public ValueUnit? Speed { get; set; }

    [JsonPropertyName("scale")]
    public int? Scale { get; set; }
}

public class WindDirection
{
    [JsonPropertyName("degree")]
    public int? Degree { get; set; }

    [JsonPropertyName("compass")]
    public string? Compass { get; set; }
}

/// <summary>
/// 实时天气中的降水数据。
/// </summary>
public class Precipitation
{
    [JsonPropertyName("amount")]
    public ValueUnit? Amount { get; set; }

    [JsonPropertyName("intensity")]
    public ValueUnit? Intensity { get; set; }

    [JsonPropertyName("type")]
    public string? Type { get; set; }
}

/// <summary>
/// 预报中的降水数据。
/// </summary>
public class ForecastPrecipitation
{
    [JsonPropertyName("amount")]
    public ValueUnit? Amount { get; set; }

    [JsonPropertyName("probability")]
    public double? Probability { get; set; }

    [JsonPropertyName("type")]
    public string? Type { get; set; }
}

/// <summary>
/// GET /weather/v1/current/{lat}/{lon} 的响应。
/// </summary>
public class CurrentWeatherResponse
{
    [JsonPropertyName("metadata")]
    public WeatherMetadata? Metadata { get; set; }

    [JsonPropertyName("validTime")]
    public string? ValidTime { get; set; }

    [JsonPropertyName("condition")]
    public WeatherCondition? Condition { get; set; }

    [JsonPropertyName("temperature")]
    public ValueUnit? Temperature { get; set; }

    [JsonPropertyName("feelsLike")]
    public ValueUnit? FeelsLike { get; set; }

    [JsonPropertyName("humidity")]
    public double? Humidity { get; set; }

    [JsonPropertyName("wind")]
    public Wind? Wind { get; set; }

    [JsonPropertyName("windGust")]
    public ValueUnit? WindGust { get; set; }

    [JsonPropertyName("precipitation")]
    public Precipitation? Precipitation { get; set; }

    [JsonPropertyName("pressure")]
    public ValueUnit? Pressure { get; set; }

    [JsonPropertyName("visibility")]
    public ValueUnit? Visibility { get; set; }

    [JsonPropertyName("dewPoint")]
    public ValueUnit? DewPoint { get; set; }

    [JsonPropertyName("cloudCover")]
    public double? CloudCover { get; set; }

    [JsonPropertyName("uvIndex")]
    public double? UvIndex { get; set; }
}

/// <summary>
/// GET /weather/v1/daily/{lat}/{lon} 的响应。
/// </summary>
public class DailyForecastResponse
{
    [JsonPropertyName("metadata")]
    public WeatherMetadata? Metadata { get; set; }

    [JsonPropertyName("days")]
    public List<DailyForecast>? Days { get; set; }
}

public class DailyForecast
{
    [JsonPropertyName("forecastStartTime")]
    public string? ForecastStartTime { get; set; }

    [JsonPropertyName("forecastEndTime")]
    public string? ForecastEndTime { get; set; }

    [JsonPropertyName("temperatureMax")]
    public ValueUnit? TemperatureMax { get; set; }

    [JsonPropertyName("temperatureMin")]
    public ValueUnit? TemperatureMin { get; set; }

    [JsonPropertyName("temperatureAvg")]
    public ValueUnit? TemperatureAvg { get; set; }

    [JsonPropertyName("uvIndexMax")]
    public double? UvIndexMax { get; set; }

    [JsonPropertyName("daytime")]
    public ForecastPeriod? Daytime { get; set; }

    [JsonPropertyName("nighttime")]
    public ForecastPeriod? Nighttime { get; set; }
}

public class ForecastPeriod
{
    [JsonPropertyName("condition")]
    public WeatherCondition? Condition { get; set; }

    [JsonPropertyName("temperatureMax")]
    public ValueUnit? TemperatureMax { get; set; }

    [JsonPropertyName("temperatureMin")]
    public ValueUnit? TemperatureMin { get; set; }

    [JsonPropertyName("humidity")]
    public double? Humidity { get; set; }

    [JsonPropertyName("wind")]
    public Wind? Wind { get; set; }

    [JsonPropertyName("windGustMax")]
    public ValueUnit? WindGustMax { get; set; }

    [JsonPropertyName("precipitation")]
    public ForecastPrecipitation? Precipitation { get; set; }

    [JsonPropertyName("cloudCover")]
    public double? CloudCover { get; set; }
}

/// <summary>
/// GET /geo/v2/city/lookup 的响应。
/// </summary>
public class CityLookupResponse
{
    [JsonPropertyName("code")]
    public string? Code { get; set; }

    [JsonPropertyName("location")]
    public List<CityLocation>? Location { get; set; }
}

public class CityLocation
{
    [JsonPropertyName("name")]
    public string? Name { get; set; }

    [JsonPropertyName("id")]
    public string? Id { get; set; }

    [JsonPropertyName("lat")]
    public string? Lat { get; set; }

    [JsonPropertyName("lon")]
    public string? Lon { get; set; }

    [JsonPropertyName("adm1")]
    public string? Adm1 { get; set; }

    [JsonPropertyName("adm2")]
    public string? Adm2 { get; set; }

    [JsonPropertyName("country")]
    public string? Country { get; set; }

    [JsonPropertyName("tz")]
    public string? Tz { get; set; }

    [JsonPropertyName("fxLink")]
    public string? FxLink { get; set; }

    public string DisplayName =>
        string.Join(" ", new[] { Country, Adm1, Adm2, Name }
            .Where(x => !string.IsNullOrWhiteSpace(x))
            .Distinct());
}

/// <summary>
/// 和风天气返回的错误（非 200 状态码）。
/// </summary>
public class QWeatherErrorResponse
{
    [JsonPropertyName("code")]
    public string? Code { get; set; }

    [JsonPropertyName("message")]
    public string? Message { get; set; }
}

/// <summary>
/// GET /weatheralert/v1/current/{lat}/{lon} 的响应。
/// </summary>
public class WeatherAlertResponse
{
    [JsonPropertyName("metadata")]
    public WeatherMetadata? Metadata { get; set; }

    [JsonPropertyName("alerts")]
    public List<WeatherAlert>? Alerts { get; set; }
}

public class WeatherAlert
{
    [JsonPropertyName("id")]
    public string? Id { get; set; }

    [JsonPropertyName("senderName")]
    public string? SenderName { get; set; }

    [JsonPropertyName("eventType")]
    public WeatherAlertEventType? EventType { get; set; }

    [JsonPropertyName("severity")]
    public string? Severity { get; set; }

    [JsonPropertyName("icon")]
    public string? Icon { get; set; }

    [JsonPropertyName("color")]
    public WeatherAlertColor? Color { get; set; }

    [JsonPropertyName("headline")]
    public string? Headline { get; set; }

    [JsonPropertyName("description")]
    public string? Description { get; set; }

    [JsonPropertyName("expireTime")]
    public string? ExpireTime { get; set; }
}

public class WeatherAlertEventType
{
    [JsonPropertyName("name")]
    public string? Name { get; set; }

    [JsonPropertyName("code")]
    public string? Code { get; set; }
}

public class WeatherAlertColor
{
    [JsonPropertyName("code")]
    public string? Code { get; set; }
}

/// <summary>
/// GET /v7/minutely/5m 的响应。
/// </summary>
public class MinutelyPrecipitationResponse
{
    [JsonPropertyName("code")]
    public string? Code { get; set; }

    [JsonPropertyName("updateTime")]
    public string? UpdateTime { get; set; }

    [JsonPropertyName("summary")]
    public string? Summary { get; set; }

    [JsonPropertyName("minutely")]
    public List<MinutelyPrecipitation>? Minutely { get; set; }
}

public class MinutelyPrecipitation
{
    [JsonPropertyName("fxTime")]
    public string? FxTime { get; set; }

    [JsonPropertyName("precip")]
    public string? Precip { get; set; }

    [JsonPropertyName("type")]
    public string? Type { get; set; }
}

/// <summary>
/// GET /v7/air/now 的响应。
/// </summary>
public class AirQualityResponse
{
    [JsonPropertyName("code")]
    public string? Code { get; set; }

    [JsonPropertyName("now")]
    public AirQualityNow? Now { get; set; }
}

public class AirQualityNow
{
    [JsonPropertyName("pubTime")]
    public string? PublishTime { get; set; }

    [JsonPropertyName("aqi")]
    public string? Aqi { get; set; }

    [JsonPropertyName("level")]
    public string? Level { get; set; }

    [JsonPropertyName("category")]
    public string? Category { get; set; }

    [JsonPropertyName("primary")]
    public string? Primary { get; set; }

    [JsonPropertyName("pm10")]
    public string? Pm10 { get; set; }

    [JsonPropertyName("pm2p5")]
    public string? Pm25 { get; set; }
}
