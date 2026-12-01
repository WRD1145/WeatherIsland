using System.Globalization;
using System.Net;
using System.Text.Json;
using ClassIslandWeather.Models;

namespace ClassIslandWeather.Services;

/// <summary>
/// 一次提供商请求返回的原始天气数据。
/// </summary>
public sealed class ProviderWeatherResult
{
    public CurrentWeatherResponse? Current { get; init; }

    public DailyForecastResponse? Daily { get; init; }

    public WeatherAlertResponse? Alerts { get; init; }

    public MinutelyPrecipitationResponse? Minutely { get; init; }

    public AirQualityNow? AirQuality { get; init; }
}

/// <summary>
/// 统一调度不同天气提供商的 API，并把响应映射为插件内部模型。
/// </summary>
public sealed class WeatherProviderClient
{
    private readonly HttpClient _http;
    private readonly PluginSettings _settings;
    private readonly QWeatherClient _qweather;

    public WeatherProviderClient(HttpClient http, PluginSettings settings, QWeatherClient qweather)
    {
        _http = http;
        _settings = settings;
        _qweather = qweather;
    }

    public async Task<ProviderWeatherResult> GetWeatherAsync(
        WeatherApiProfile profile,
        bool needAlerts,
        bool needMinutely,
        bool needAirQuality,
        CancellationToken cancellationToken)
    {
        return profile.ProviderKind switch
        {
            WeatherProviderKind.QWeather => await GetQWeatherAsync(profile, needAlerts, needMinutely, needAirQuality, cancellationToken),
            WeatherProviderKind.Amap => await GetAmapAsync(profile, cancellationToken),
            WeatherProviderKind.Seniverse => await GetSeniverseAsync(profile, cancellationToken),
            WeatherProviderKind.OpenWeather => await GetOpenWeatherAsync(profile, needAlerts, needMinutely, needAirQuality, cancellationToken),
            WeatherProviderKind.AccuWeather => await GetAccuWeatherAsync(profile, needAlerts, cancellationToken),
            WeatherProviderKind.VisualCrossing => await GetVisualCrossingAsync(profile, needAlerts, cancellationToken),
            WeatherProviderKind.OpenMeteo => await GetOpenMeteoAsync(profile, needAirQuality, cancellationToken),
            WeatherProviderKind.WeatherApi => await GetWeatherApiAsync(profile, needAlerts, needAirQuality, cancellationToken),
            _ => throw new QWeatherException($"不支持提供商「{profile.ProviderKind}」。")
        };
    }

    public Task<CityLookupResponse> LookupCityAsync(
        WeatherApiProfile profile,
        string keyword,
        CancellationToken cancellationToken = default)
    {
        return profile.ProviderKind switch
        {
            WeatherProviderKind.QWeather => _qweather.LookupCityAsync(profile, keyword, cancellationToken),
            WeatherProviderKind.Amap => LookupAmapCityAsync(profile, keyword, cancellationToken),
            WeatherProviderKind.OpenWeather => LookupOpenWeatherCityAsync(profile, keyword, cancellationToken),
            WeatherProviderKind.OpenMeteo => LookupOpenMeteoCityAsync(profile, keyword, cancellationToken),
            WeatherProviderKind.WeatherApi => LookupWeatherApiCityAsync(profile, keyword, cancellationToken),
            _ => Task.FromException<CityLookupResponse>(
                new QWeatherException("当前提供商不支持城市搜索，请手动填写经纬度。"))
        };
    }

    private async Task<ProviderWeatherResult> GetQWeatherAsync(
        WeatherApiProfile profile,
        bool needAlerts,
        bool needMinutely,
        bool needAirQuality,
        CancellationToken cancellationToken)
    {
        var currentTask = _qweather.GetCurrentWeatherAsync(profile, cancellationToken);
        var dailyTask = _qweather.GetDailyForecastAsync(profile, cancellationToken);
        var alertTask = needAlerts
            ? TryAsync(() => _qweather.GetWeatherAlertsAsync(profile, cancellationToken))
            : null;
        var minutelyTask = needMinutely
            ? TryAsync(() => _qweather.GetMinutelyPrecipitationAsync(profile, cancellationToken))
            : null;
        var airQualityTask = needAirQuality
            ? TryAsync(() => _qweather.GetAirQualityAsync(profile, cancellationToken))
            : null;

        var tasks = new List<Task> { currentTask, dailyTask };
        if (alertTask is not null) tasks.Add(alertTask);
        if (minutelyTask is not null) tasks.Add(minutelyTask);
        if (airQualityTask is not null) tasks.Add(airQualityTask);
        await Task.WhenAll(tasks).ConfigureAwait(false);

        return new ProviderWeatherResult
        {
            Current = await currentTask.ConfigureAwait(false),
            Daily = await dailyTask.ConfigureAwait(false),
            Alerts = alertTask?.Result,
            Minutely = minutelyTask?.Result,
            AirQuality = airQualityTask?.Result?.Now
        };
    }

    private async Task<ProviderWeatherResult> GetAmapAsync(
        WeatherApiProfile profile,
        CancellationToken cancellationToken)
    {
        var key = RequireKey(profile);
        var adcode = await ResolveAmapAdcodeAsync(profile, key, cancellationToken).ConfigureAwait(false);
        var url = BuildUrl("https://restapi.amap.com/v3/weather/weatherInfo",
            ("key", key), ("city", adcode), ("extensions", "all"));
        using var doc = await GetJsonAsync(url, cancellationToken).ConfigureAwait(false);
        var root = doc.RootElement;
        EnsureAmapOk(root);

        var lives = root.TryGetProperty("lives", out var livesElement) && livesElement.ValueKind == JsonValueKind.Array
            ? livesElement.EnumerateArray().FirstOrDefault()
            : default;
        if (lives.ValueKind != JsonValueKind.Object)
            throw new QWeatherException("高德天气未返回实况数据。");

        var current = new CurrentWeatherResponse
        {
            Condition = new WeatherCondition { Text = GetString(lives, "weather") },
            Temperature = GetNumberUnit(lives, "temperature", "°C"),
            Humidity = ParseDouble(GetString(lives, "humidity")),
            Wind = new Wind
            {
                Speed = new ValueUnit
                {
                    Value = ParseFirstNumber(GetString(lives, "windpower")),
                    Unit = "级"
                },
                Direction = new WindDirection { Compass = GetString(lives, "winddirection") }
            },
            ValidTime = GetString(lives, "reporttime")
        };

        var days = new List<DailyForecast>();
        if (root.TryGetProperty("forecasts", out var forecastsElement) &&
            forecastsElement.ValueKind == JsonValueKind.Array)
        {
            var forecast = forecastsElement.EnumerateArray().FirstOrDefault();
            if (forecast.ValueKind == JsonValueKind.Object &&
                forecast.TryGetProperty("casts", out var castsElement) &&
                castsElement.ValueKind == JsonValueKind.Array)
            {
                foreach (var cast in castsElement.EnumerateArray().Take(10))
                {
                    days.Add(new DailyForecast
                    {
                        ForecastStartTime = GetString(cast, "date"),
                        TemperatureMax = GetNumberUnit(cast, "daytemp", "°C"),
                        TemperatureMin = GetNumberUnit(cast, "nighttemp", "°C"),
                        Daytime = new ForecastPeriod
                        {
                            Condition = new WeatherCondition { Text = GetString(cast, "dayweather") }
                        },
                        Nighttime = new ForecastPeriod
                        {
                            Condition = new WeatherCondition { Text = GetString(cast, "nightweather") }
                        }
                    });
                }
            }
        }

        return new ProviderWeatherResult
        {
            Current = current,
            Daily = new DailyForecastResponse { Days = days }
        };
    }

    private async Task<ProviderWeatherResult> GetSeniverseAsync(
        WeatherApiProfile profile,
        CancellationToken cancellationToken)
    {
        var key = RequireKey(profile);
        var location = $"{_settings.Latitude}:{_settings.Longitude}";
        var nowUrl = BuildUrl("https://api.seniverse.com/v3/weather/now.json",
            ("key", key), ("location", location), ("language", "zh-Hans"), ("unit", "c"));
        var dailyUrl = BuildUrl("https://api.seniverse.com/v3/weather/daily.json",
            ("key", key), ("location", location), ("language", "zh-Hans"), ("unit", "c"),
            ("start", "0"), ("days", Math.Clamp(_settings.ForecastDays, 1, 10).ToString(CultureInfo.InvariantCulture)));

        using var nowDoc = await GetJsonAsync(nowUrl, cancellationToken).ConfigureAwait(false);
        using var dailyDoc = await GetJsonAsync(dailyUrl, cancellationToken).ConfigureAwait(false);

        var now = GetSeniverseFirst(nowDoc.RootElement, "now");
        if (now.ValueKind != JsonValueKind.Object)
            throw new QWeatherException("心知天气未返回实况数据。");
        var current = new CurrentWeatherResponse
        {
            Condition = new WeatherCondition
            {
                Text = GetString(now, "text"),
                Code = GetString(now, "code")
            },
            Temperature = GetNumberUnit(now, "temperature", "°C"),
            FeelsLike = GetNumberUnit(now, "feels_like", "°C"),
            Humidity = ParseDouble(GetString(now, "humidity")),
            Pressure = GetNumberUnit(now, "pressure", "hPa"),
            Wind = new Wind
            {
                Speed = GetNumberUnit(now, "wind_speed", "km/h"),
                Direction = new WindDirection { Compass = GetString(now, "wind_direction") },
                Scale = (int?)ParseDouble(GetString(now, "wind_scale"))
            }
        };

        var days = new List<DailyForecast>();
        if (dailyDoc.RootElement.TryGetProperty("results", out var results) &&
            results.ValueKind == JsonValueKind.Array)
        {
            var first = results.EnumerateArray().FirstOrDefault();
            if (first.ValueKind == JsonValueKind.Object &&
                first.TryGetProperty("daily", out var daily) &&
                daily.ValueKind == JsonValueKind.Array)
            {
                foreach (var day in daily.EnumerateArray().Take(10))
                {
                    days.Add(new DailyForecast
                    {
                        ForecastStartTime = GetString(day, "date"),
                        TemperatureMax = GetNumberUnit(day, "high", "°C"),
                        TemperatureMin = GetNumberUnit(day, "low", "°C"),
                        Daytime = new ForecastPeriod
                        {
                            Condition = new WeatherCondition { Text = GetString(day, "text_day") }
                        },
                        Nighttime = new ForecastPeriod
                        {
                            Condition = new WeatherCondition { Text = GetString(day, "text_night") }
                        }
                    });
                }
            }
        }

        return new ProviderWeatherResult
        {
            Current = current,
            Daily = new DailyForecastResponse { Days = days }
        };
    }

    private async Task<ProviderWeatherResult> GetOpenWeatherAsync(
        WeatherApiProfile profile,
        bool needAlerts,
        bool needMinutely,
        bool needAirQuality,
        CancellationToken cancellationToken)
    {
        var key = RequireKey(profile);
        var url = BuildUrl("https://api.openweathermap.org/data/3.0/onecall",
            ("lat", _settings.Latitude), ("lon", _settings.Longitude), ("appid", key),
            ("units", "metric"), ("lang", "zh_cn"));
        using var doc = await GetJsonAsync(url, cancellationToken).ConfigureAwait(false);
        var root = doc.RootElement;

        var currentElement = root.TryGetProperty("current", out var c) ? c : default;
        var weather = GetFirstArrayObject(currentElement, "weather");
        var current = new CurrentWeatherResponse
        {
            Condition = new WeatherCondition
            {
                Text = GetString(weather, "description"),
                Code = GetString(weather, "icon")
            },
            Temperature = GetNumberUnit(currentElement, "temp", "°C"),
            FeelsLike = GetNumberUnit(currentElement, "feels_like", "°C"),
            Humidity = ParseDouble(GetString(currentElement, "humidity")),
            Pressure = GetNumberUnit(currentElement, "pressure", "hPa"),
            Wind = new Wind
            {
                Speed = GetNumberUnit(currentElement, "wind_speed", "m/s"),
                Direction = new WindDirection
                {
                    Degree = (int?)ParseDouble(GetString(currentElement, "wind_deg"))
                }
            },
            ValidTime = UnixToIso(GetLong(currentElement, "dt"))
        };

        var days = new List<DailyForecast>();
        if (root.TryGetProperty("daily", out var daily) && daily.ValueKind == JsonValueKind.Array)
        {
            foreach (var day in daily.EnumerateArray().Take(10))
            {
                var temp = day.TryGetProperty("temp", out var t) ? t : default;
                var dayWeather = GetFirstArrayObject(day, "weather");
                days.Add(new DailyForecast
                {
                    ForecastStartTime = UnixToIso(GetLong(day, "dt")),
                    TemperatureMax = GetNumberUnit(temp, "max", "°C"),
                    TemperatureMin = GetNumberUnit(temp, "min", "°C"),
                    Daytime = new ForecastPeriod
                    {
                        Condition = new WeatherCondition
                        {
                            Text = GetString(dayWeather, "description"),
                            Code = GetString(dayWeather, "icon")
                        }
                    },
                    Nighttime = new ForecastPeriod
                    {
                        Condition = new WeatherCondition { Text = GetString(dayWeather, "description") }
                    }
                });
            }
        }

        WeatherAlertResponse? alerts = null;
        if (needAlerts && root.TryGetProperty("alerts", out var alertArray) &&
            alertArray.ValueKind == JsonValueKind.Array)
        {
            var list = new List<WeatherAlert>();
            foreach (var item in alertArray.EnumerateArray())
            {
                var name = GetString(item, "event") ?? "天气预警";
                list.Add(new WeatherAlert
                {
                    Id = GetString(item, "id"),
                    SenderName = GetString(item, "sender_name"),
                    EventType = new WeatherAlertEventType { Name = name },
                    Headline = name,
                    Description = GetString(item, "description"),
                    Icon = "9999"
                });
            }
            alerts = new WeatherAlertResponse { Alerts = list };
        }

        MinutelyPrecipitationResponse? minutely = null;
        if (needMinutely && root.TryGetProperty("minutely", out var minuteArray) &&
            minuteArray.ValueKind == JsonValueKind.Array)
        {
            var list = new List<MinutelyPrecipitation>();
            foreach (var item in minuteArray.EnumerateArray())
            {
                list.Add(new MinutelyPrecipitation
                {
                    FxTime = UnixToIso(GetLong(item, "dt")),
                    Precip = GetDoubleText(item, "precipitation")
                });
            }
            minutely = new MinutelyPrecipitationResponse { Minutely = list };
        }

        AirQualityNow? airQuality = null;
        if (needAirQuality)
        {
            airQuality = await GetOpenWeatherAirQualityAsync(profile, key, cancellationToken).ConfigureAwait(false);
        }

        return new ProviderWeatherResult
        {
            Current = current,
            Daily = new DailyForecastResponse { Days = days },
            Alerts = alerts,
            Minutely = minutely,
            AirQuality = airQuality
        };
    }

    private async Task<AirQualityNow?> GetOpenWeatherAirQualityAsync(
        WeatherApiProfile profile,
        string key,
        CancellationToken cancellationToken)
    {
        var url = BuildUrl("https://api.openweathermap.org/data/2.5/air_pollution",
            ("lat", _settings.Latitude), ("lon", _settings.Longitude), ("appid", key));
        try
        {
            using var doc = await GetJsonAsync(url, cancellationToken).ConfigureAwait(false);
            if (!doc.RootElement.TryGetProperty("list", out var list) ||
                list.ValueKind != JsonValueKind.Array)
                return null;
            var first = list.EnumerateArray().FirstOrDefault();
            var main = first.ValueKind == JsonValueKind.Object &&
                       first.TryGetProperty("main", out var mainElement)
                ? mainElement
                : default;
            var value = GetString(main, "aqi");
            var category = value switch
            {
                "1" => "优",
                "2" => "良",
                "3" => "轻度污染",
                "4" => "中度污染",
                "5" => "重度污染",
                _ => null
            };
            return new AirQualityNow { Aqi = value, Category = category, Level = value };
        }
        catch
        {
            return null;
        }
    }

    private async Task<ProviderWeatherResult> GetWeatherApiAsync(
        WeatherApiProfile profile,
        bool needAlerts,
        bool needAirQuality,
        CancellationToken cancellationToken)
    {
        var key = RequireKey(profile);
        var days = Math.Clamp(_settings.ForecastDays, 1, 10);
        var url = BuildUrl("https://api.weatherapi.com/v1/forecast.json",
            ("key", key), ("q", $"{_settings.Latitude},{_settings.Longitude}"),
            ("days", days.ToString(CultureInfo.InvariantCulture)),
            ("aqi", needAirQuality ? "yes" : "no"),
            ("alerts", needAlerts ? "yes" : "no"),
            ("lang", "zh"));
        using var doc = await GetJsonAsync(url, cancellationToken).ConfigureAwait(false);
        var root = doc.RootElement;

        var currentElement = root.TryGetProperty("current", out var c) ? c : default;
        var condition = currentElement.TryGetProperty("condition", out var cond) ? cond : default;
        var current = new CurrentWeatherResponse
        {
            Condition = new WeatherCondition
            {
                Text = GetString(condition, "text"),
                Code = GetString(condition, "code")
            },
            Temperature = GetNumberUnit(currentElement, "temp_c", "°C"),
            FeelsLike = GetNumberUnit(currentElement, "feelslike_c", "°C"),
            Humidity = ParseDouble(GetString(currentElement, "humidity")),
            Pressure = GetNumberUnit(currentElement, "pressure_mb", "hPa"),
            Wind = new Wind
            {
                Speed = GetNumberUnit(currentElement, "wind_kph", "km/h"),
                Direction = new WindDirection
                {
                    Degree = (int?)ParseDouble(GetString(currentElement, "wind_degree")),
                    Compass = GetString(currentElement, "wind_dir")
                }
            },
            ValidTime = GetString(currentElement, "last_updated")
        };

        AirQualityNow? airQuality = null;
        if (needAirQuality && currentElement.TryGetProperty("air_quality", out var aq))
        {
            var index = GetString(aq, "us-epa-index");
            airQuality = new AirQualityNow
            {
                Aqi = index,
                Category = index switch
                {
                    "1" => "优",
                    "2" => "良",
                    "3" => "轻度污染",
                    "4" => "中度污染",
                    "5" => "重度污染",
                    "6" => "严重污染",
                    _ => null
                },
                Pm25 = GetString(aq, "pm2_5"),
                Pm10 = GetString(aq, "pm10")
            };
        }

        var daysList = new List<DailyForecast>();
        if (root.TryGetProperty("forecast", out var forecast) &&
            forecast.TryGetProperty("forecastday", out var forecastDays) &&
            forecastDays.ValueKind == JsonValueKind.Array)
        {
            foreach (var day in forecastDays.EnumerateArray().Take(days))
            {
                var dayInfo = day.TryGetProperty("day", out var d) ? d : default;
                var dayCondition = dayInfo.TryGetProperty("condition", out var dc) ? dc : default;
                daysList.Add(new DailyForecast
                {
                    ForecastStartTime = GetString(day, "date"),
                    TemperatureMax = GetNumberUnit(dayInfo, "maxtemp_c", "°C"),
                    TemperatureMin = GetNumberUnit(dayInfo, "mintemp_c", "°C"),
                    Daytime = new ForecastPeriod
                    {
                        Condition = new WeatherCondition
                        {
                            Text = GetString(dayCondition, "text"),
                            Code = GetString(dayCondition, "code")
                        }
                    },
                    Nighttime = new ForecastPeriod
                    {
                        Condition = new WeatherCondition { Text = GetString(dayCondition, "text") }
                    }
                });
            }
        }

        WeatherAlertResponse? alerts = null;
        if (needAlerts && root.TryGetProperty("alerts", out var alertBlock) &&
            alertBlock.TryGetProperty("alert", out var alertArray) &&
            alertArray.ValueKind == JsonValueKind.Array)
        {
            var list = new List<WeatherAlert>();
            foreach (var item in alertArray.EnumerateArray())
            {
                var name = GetString(item, "event") ?? GetString(item, "headline") ?? "天气预警";
                list.Add(new WeatherAlert
                {
                    Id = GetString(item, "id"),
                    EventType = new WeatherAlertEventType { Name = name },
                    Severity = GetString(item, "severity"),
                    Headline = GetString(item, "headline") ?? name,
                    Description = GetString(item, "desc"),
                    ExpireTime = GetString(item, "expires"),
                    Icon = "9999"
                });
            }
            alerts = new WeatherAlertResponse { Alerts = list };
        }

        return new ProviderWeatherResult
        {
            Current = current,
            Daily = new DailyForecastResponse { Days = daysList },
            Alerts = alerts,
            AirQuality = airQuality
        };
    }

    private async Task<CityLookupResponse> LookupWeatherApiCityAsync(
        WeatherApiProfile profile,
        string keyword,
        CancellationToken cancellationToken)
    {
        var key = RequireKey(profile);
        var url = BuildUrl("https://api.weatherapi.com/v1/search.json",
            ("key", key), ("q", keyword), ("lang", "zh"));
        using var doc = await GetJsonAsync(url, cancellationToken).ConfigureAwait(false);
        var result = new List<CityLocation>();
        if (doc.RootElement.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in doc.RootElement.EnumerateArray())
            {
                result.Add(new CityLocation
                {
                    Name = GetString(item, "name"),
                    Adm1 = GetString(item, "region"),
                    Country = GetString(item, "country"),
                    Lat = GetString(item, "lat"),
                    Lon = GetString(item, "lon")
                });
            }
        }
        return new CityLookupResponse { Code = "200", Location = result };
    }

    private async Task<ProviderWeatherResult> GetOpenMeteoAsync(
        WeatherApiProfile profile,
        bool needAirQuality,
        CancellationToken cancellationToken)
    {
        var days = Math.Clamp(_settings.ForecastDays, 1, 16);
        var url = BuildUrl("https://api.open-meteo.com/v1/forecast",
            ("latitude", _settings.Latitude), ("longitude", _settings.Longitude),
            ("current", "temperature_2m,relative_humidity_2m,apparent_temperature,pressure_msl,wind_speed_10m,wind_direction_10m,weather_code"),
            ("daily", "weather_code,temperature_2m_max,temperature_2m_min"),
            ("timezone", "auto"),
            ("forecast_days", days.ToString(CultureInfo.InvariantCulture)),
            ("wind_speed_unit", "kmh"));
        using var doc = await GetJsonAsync(url, cancellationToken).ConfigureAwait(false);
        var root = doc.RootElement;

        var currentElement = root.TryGetProperty("current", out var c) ? c : default;
        var currentCode = (int?)ParseDouble(GetString(currentElement, "weather_code"));
        var current = new CurrentWeatherResponse
        {
            Condition = new WeatherCondition
            {
                Text = WmoWeatherText(currentCode),
                Code = currentCode?.ToString(CultureInfo.InvariantCulture)
            },
            Temperature = GetNumberUnit(currentElement, "temperature_2m", "°C"),
            FeelsLike = GetNumberUnit(currentElement, "apparent_temperature", "°C"),
            Humidity = ParseDouble(GetString(currentElement, "relative_humidity_2m")),
            Pressure = GetNumberUnit(currentElement, "pressure_msl", "hPa"),
            Wind = new Wind
            {
                Speed = GetNumberUnit(currentElement, "wind_speed_10m", "km/h"),
                Direction = new WindDirection
                {
                    Degree = (int?)ParseDouble(GetString(currentElement, "wind_direction_10m"))
                }
            },
            ValidTime = GetString(currentElement, "time")
        };

        var dailyList = new List<DailyForecast>();
        if (root.TryGetProperty("daily", out var daily) &&
            daily.ValueKind == JsonValueKind.Object &&
            daily.TryGetProperty("time", out var times) &&
            times.ValueKind == JsonValueKind.Array)
        {
            var timeArray = times.EnumerateArray().ToArray();
            for (var i = 0; i < timeArray.Length; i++)
            {
                var code = GetArrayInt(daily, "weather_code", i);
                dailyList.Add(new DailyForecast
                {
                    ForecastStartTime = timeArray[i].ToString(),
                    TemperatureMax = GetArrayNumberUnit(daily, "temperature_2m_max", i, "°C"),
                    TemperatureMin = GetArrayNumberUnit(daily, "temperature_2m_min", i, "°C"),
                    Daytime = new ForecastPeriod
                    {
                        Condition = new WeatherCondition
                        {
                            Text = WmoWeatherText(code),
                            Code = code?.ToString(CultureInfo.InvariantCulture)
                        }
                    },
                    Nighttime = new ForecastPeriod
                    {
                        Condition = new WeatherCondition { Text = WmoWeatherText(code) }
                    }
                });
            }
        }

        AirQualityNow? airQuality = null;
        if (needAirQuality)
            airQuality = await GetOpenMeteoAirQualityAsync(profile, cancellationToken).ConfigureAwait(false);

        return new ProviderWeatherResult
        {
            Current = current,
            Daily = new DailyForecastResponse { Days = dailyList },
            AirQuality = airQuality
        };
    }

    private async Task<AirQualityNow?> GetOpenMeteoAirQualityAsync(
        WeatherApiProfile profile,
        CancellationToken cancellationToken)
    {
        var url = BuildUrl("https://air-quality-api.open-meteo.com/v1/air-quality",
            ("latitude", _settings.Latitude), ("longitude", _settings.Longitude),
            ("current", "us_aqi,pm2_5,pm10"), ("timezone", "auto"));
        try
        {
            using var doc = await GetJsonAsync(url, cancellationToken).ConfigureAwait(false);
            if (!doc.RootElement.TryGetProperty("current", out var current))
                return null;
            var aqi = GetString(current, "us_aqi");
            var aqiValue = ParseDouble(aqi);
            var category = aqiValue switch
            {
                null => null,
                <= 50 => "优",
                <= 100 => "良",
                <= 150 => "轻度污染",
                <= 200 => "中度污染",
                <= 300 => "重度污染",
                _ => "严重污染"
            };
            return new AirQualityNow
            {
                Aqi = aqi,
                Category = category,
                Pm25 = GetString(current, "pm2_5"),
                Pm10 = GetString(current, "pm10")
            };
        }
        catch
        {
            return null;
        }
    }

    private async Task<CityLookupResponse> LookupOpenMeteoCityAsync(
        WeatherApiProfile profile,
        string keyword,
        CancellationToken cancellationToken)
    {
        var url = BuildUrl("https://geocoding-api.open-meteo.com/v1/search",
            ("name", keyword), ("count", "5"), ("language", "zh"), ("format", "json"));
        using var doc = await GetJsonAsync(url, cancellationToken).ConfigureAwait(false);
        var result = new List<CityLocation>();
        if (doc.RootElement.TryGetProperty("results", out var results) &&
            results.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in results.EnumerateArray())
            {
                result.Add(new CityLocation
                {
                    Name = GetString(item, "name"),
                    Adm1 = GetString(item, "admin1"),
                    Country = GetString(item, "country"),
                    Lat = GetString(item, "latitude"),
                    Lon = GetString(item, "longitude")
                });
            }
        }
        return new CityLookupResponse { Code = "200", Location = result };
    }

    private static string WmoWeatherText(int? code) => code switch
    {
        0 => "晴",
        1 => "少云",
        2 => "多云",
        3 => "阴",
        45 or 48 => "雾",
        51 or 53 or 55 => "毛毛雨",
        56 or 57 => "冻雨",
        61 or 63 or 65 => "雨",
        66 or 67 => "冻雨",
        71 or 73 or 75 => "雪",
        77 => "雪粒",
        80 or 81 or 82 => "阵雨",
        85 or 86 => "阵雪",
        95 => "雷阵雨",
        96 or 99 => "雷阵雨伴冰雹",
        _ => "未知"
    };

    private static int? GetArrayInt(JsonElement element, string property, int index)
    {
        if (element.TryGetProperty(property, out var array) &&
            array.ValueKind == JsonValueKind.Array)
        {
            var item = array.EnumerateArray().ElementAtOrDefault(index);
            return (int?)ParseDouble(item.ToString());
        }
        return null;
    }

    private static ValueUnit? GetArrayNumberUnit(JsonElement element, string property, int index, string unit)
    {
        if (!element.TryGetProperty(property, out var array) ||
            array.ValueKind != JsonValueKind.Array)
            return null;
        var item = array.EnumerateArray().ElementAtOrDefault(index);
        var value = ParseDouble(item.ToString());
        return value is null ? null : new ValueUnit { Value = value, Unit = unit };
    }

    private async Task<ProviderWeatherResult> GetAccuWeatherAsync(
        WeatherApiProfile profile,
        bool needAlerts,
        CancellationToken cancellationToken)
    {
        var key = RequireKey(profile);
        var locationKey = await ResolveAccuWeatherLocationKeyAsync(profile, key, cancellationToken).ConfigureAwait(false);
        var currentUrl = $"https://dataservice.accuweather.com/currentconditions/v1/{Uri.EscapeDataString(locationKey)}" +
                         $"?apikey={Uri.EscapeDataString(key)}&language=zh-cn&details=true";
        var dailyUrl = $"https://dataservice.accuweather.com/forecasts/v1/daily/5day/{Uri.EscapeDataString(locationKey)}" +
                       $"?apikey={Uri.EscapeDataString(key)}&language=zh-cn&metric=true";

        using var currentDoc = await GetJsonAsync(currentUrl, cancellationToken).ConfigureAwait(false);
        using var dailyDoc = await GetJsonAsync(dailyUrl, cancellationToken).ConfigureAwait(false);

        var currentElement = currentDoc.RootElement.ValueKind == JsonValueKind.Array
            ? currentDoc.RootElement.EnumerateArray().FirstOrDefault()
            : default;
        if (currentElement.ValueKind != JsonValueKind.Object)
            throw new QWeatherException("AccuWeather 未返回实况数据。");

        var temperature = GetNested(currentElement, "Temperature", "Metric");
        var realFeel = GetNested(currentElement, "RealFeelTemperature", "Metric");
        var pressure = GetNested(currentElement, "Pressure", "Metric");
        var wind = currentElement.TryGetProperty("Wind", out var windElement) ? windElement : default;
        var windSpeed = GetNested(wind, "Speed", "Metric");

        var current = new CurrentWeatherResponse
        {
            Condition = new WeatherCondition { Text = GetString(currentElement, "WeatherText") },
            Temperature = GetNumberUnit(temperature, "Value", "°C"),
            FeelsLike = GetNumberUnit(realFeel, "Value", "°C"),
            Humidity = ParseDouble(GetString(currentElement, "RelativeHumidity")),
            Pressure = GetNumberUnit(pressure, "Value", "hPa"),
            Wind = new Wind
            {
                Speed = GetNumberUnit(windSpeed, "Value", "km/h"),
                Direction = new WindDirection
                {
                    Degree = (int?)ParseDouble(GetString(GetNested(wind, "Direction"), "Degrees"))
                }
            },
            ValidTime = GetString(currentElement, "LocalObservationDateTime")
        };

        var days = new List<DailyForecast>();
        if (dailyDoc.RootElement.TryGetProperty("DailyForecasts", out var dailyArray) &&
            dailyArray.ValueKind == JsonValueKind.Array)
        {
            foreach (var day in dailyArray.EnumerateArray().Take(10))
            {
                var temp = day.TryGetProperty("Temperature", out var t) ? t : default;
                var dayPart = day.TryGetProperty("Day", out var dp) ? dp : default;
                var nightPart = day.TryGetProperty("Night", out var np) ? np : default;
                days.Add(new DailyForecast
                {
                    ForecastStartTime = GetString(day, "Date"),
                    TemperatureMax = GetNumberUnit(GetNested(temp, "Maximum"), "Value", "°C"),
                    TemperatureMin = GetNumberUnit(GetNested(temp, "Minimum"), "Value", "°C"),
                    Daytime = new ForecastPeriod
                    {
                        Condition = new WeatherCondition { Text = GetString(dayPart, "IconPhrase") }
                    },
                    Nighttime = new ForecastPeriod
                    {
                        Condition = new WeatherCondition { Text = GetString(nightPart, "IconPhrase") }
                    }
                });
            }
        }

        WeatherAlertResponse? alerts = null;
        if (needAlerts)
        {
            var alertsUrl = $"https://dataservice.accuweather.com/alerts/v1/{Uri.EscapeDataString(locationKey)}" +
                            $"?apikey={Uri.EscapeDataString(key)}&language=zh-cn&details=true";
            try
            {
                using var alertDoc = await GetJsonAsync(alertsUrl, cancellationToken).ConfigureAwait(false);
                if (alertDoc.RootElement.ValueKind == JsonValueKind.Array)
                {
                    var list = new List<WeatherAlert>();
                    foreach (var item in alertDoc.RootElement.EnumerateArray())
                    {
                        var name = GetString(item, "EventName") ?? "天气预警";
                        list.Add(new WeatherAlert
                        {
                            Id = GetString(item, "AlertID"),
                            SenderName = GetString(item, "SenderName"),
                            EventType = new WeatherAlertEventType { Name = name },
                            Severity = GetString(item, "Severity"),
                            Headline = name,
                            Description = GetString(item, "Description"),
                            ExpireTime = GetString(item, "EndTime"),
                            Icon = "9999"
                        });
                    }
                    alerts = new WeatherAlertResponse { Alerts = list };
                }
            }
            catch
            {
                // 预警是可选数据；失败不影响主天气。
            }
        }

        return new ProviderWeatherResult
        {
            Current = current,
            Daily = new DailyForecastResponse { Days = days },
            Alerts = alerts
        };
    }

    private async Task<ProviderWeatherResult> GetVisualCrossingAsync(
        WeatherApiProfile profile,
        bool needAlerts,
        CancellationToken cancellationToken)
    {
        var key = RequireKey(profile);
        var url = $"https://weather.visualcrossing.com/VisualCrossingWebServices/rest/services/timeline/" +
                  $"{Uri.EscapeDataString(_settings.Latitude)},{Uri.EscapeDataString(_settings.Longitude)}" +
                  $"?unitGroup=metric&include=current,days,alerts&key={Uri.EscapeDataString(key)}" +
                  $"&contentType=json&lang=zh";
        using var doc = await GetJsonAsync(url, cancellationToken).ConfigureAwait(false);
        var root = doc.RootElement;

        var currentElement = root.TryGetProperty("currentConditions", out var c) ? c : default;
        var current = new CurrentWeatherResponse
        {
            Condition = new WeatherCondition { Text = GetString(currentElement, "conditions") },
            Temperature = GetNumberUnit(currentElement, "temp", "°C"),
            FeelsLike = GetNumberUnit(currentElement, "feelslike", "°C"),
            Humidity = ParseDouble(GetString(currentElement, "humidity")),
            Pressure = GetNumberUnit(currentElement, "pressure", "hPa"),
            Wind = new Wind
            {
                Speed = GetNumberUnit(currentElement, "windspeed", "km/h"),
                Direction = new WindDirection
                {
                    Degree = (int?)ParseDouble(GetString(currentElement, "winddir"))
                }
            },
            ValidTime = GetString(currentElement, "datetime")
        };

        var days = new List<DailyForecast>();
        if (root.TryGetProperty("days", out var daily) && daily.ValueKind == JsonValueKind.Array)
        {
            foreach (var day in daily.EnumerateArray().Take(10))
            {
                var description = GetString(day, "conditions") ?? GetString(day, "description");
                days.Add(new DailyForecast
                {
                    ForecastStartTime = GetString(day, "datetime"),
                    TemperatureMax = GetNumberUnit(day, "tempmax", "°C"),
                    TemperatureMin = GetNumberUnit(day, "tempmin", "°C"),
                    Daytime = new ForecastPeriod
                    {
                        Condition = new WeatherCondition { Text = description }
                    },
                    Nighttime = new ForecastPeriod
                    {
                        Condition = new WeatherCondition { Text = description }
                    }
                });
            }
        }

        WeatherAlertResponse? alerts = null;
        if (needAlerts && root.TryGetProperty("alerts", out var alertArray) &&
            alertArray.ValueKind == JsonValueKind.Array)
        {
            var list = new List<WeatherAlert>();
            foreach (var item in alertArray.EnumerateArray())
            {
                var name = GetString(item, "event") ?? "天气预警";
                list.Add(new WeatherAlert
                {
                    Id = GetString(item, "id"),
                    EventType = new WeatherAlertEventType { Name = name },
                    Severity = GetString(item, "severity"),
                    Headline = name,
                    Description = GetString(item, "description"),
                    ExpireTime = GetString(item, "ends"),
                    Icon = "9999"
                });
            }
            alerts = new WeatherAlertResponse { Alerts = list };
        }

        return new ProviderWeatherResult
        {
            Current = current,
            Daily = new DailyForecastResponse { Days = days },
            Alerts = alerts
        };
    }

    private async Task<string> ResolveAmapAdcodeAsync(
        WeatherApiProfile profile,
        string key,
        CancellationToken cancellationToken)
    {
        var geoUrl = BuildUrl("https://restapi.amap.com/v3/geocode/regeo",
            ("key", key), ("location", $"{_settings.Longitude},{_settings.Latitude}"), ("extensions", "base"));
        using (var doc = await GetJsonAsync(geoUrl, cancellationToken).ConfigureAwait(false))
        {
            EnsureAmapOk(doc.RootElement);
            if (doc.RootElement.TryGetProperty("regeocode", out var regeocode) &&
                regeocode.TryGetProperty("addressComponent", out var address) &&
                address.TryGetProperty("adcode", out var adcode) &&
                adcode.ValueKind == JsonValueKind.String &&
                !string.IsNullOrWhiteSpace(adcode.GetString()))
            {
                return adcode.GetString()!;
            }
        }

        if (!string.IsNullOrWhiteSpace(_settings.CityName))
        {
            var geocodeUrl = BuildUrl("https://restapi.amap.com/v3/geocode/geo",
                ("key", key), ("address", _settings.CityName));
            using var doc = await GetJsonAsync(geocodeUrl, cancellationToken).ConfigureAwait(false);
            EnsureAmapOk(doc.RootElement);
            if (doc.RootElement.TryGetProperty("geocodes", out var geocodes) &&
                geocodes.ValueKind == JsonValueKind.Array)
            {
                var first = geocodes.EnumerateArray().FirstOrDefault();
                var code = GetString(first, "adcode");
                if (!string.IsNullOrWhiteSpace(code))
                    return code;
            }
        }

        throw new QWeatherException("无法由当前坐标解析高德城市编码，请检查经纬度或城市名称。");
    }

    private async Task<string> ResolveAccuWeatherLocationKeyAsync(
        WeatherApiProfile profile,
        string key,
        CancellationToken cancellationToken)
    {
        var url = $"https://dataservice.accuweather.com/locations/v1/cities/geoposition/search" +
                  $"?apikey={Uri.EscapeDataString(key)}&q={Uri.EscapeDataString(_settings.Latitude)},{Uri.EscapeDataString(_settings.Longitude)}" +
                  $"&language=zh-cn&details=true";
        using var doc = await GetJsonAsync(url, cancellationToken).ConfigureAwait(false);
        var locationKey = GetString(doc.RootElement, "Key");
        if (string.IsNullOrWhiteSpace(locationKey))
            throw new QWeatherException("AccuWeather 无法由当前坐标解析 LocationKey。");
        return locationKey;
    }

    private async Task<CityLookupResponse> LookupAmapCityAsync(
        WeatherApiProfile profile,
        string keyword,
        CancellationToken cancellationToken)
    {
        var key = RequireKey(profile);
        var url = BuildUrl("https://restapi.amap.com/v3/geocode/geo",
            ("key", key), ("address", keyword));
        using var doc = await GetJsonAsync(url, cancellationToken).ConfigureAwait(false);
        EnsureAmapOk(doc.RootElement);
        var result = new List<CityLocation>();
        if (doc.RootElement.TryGetProperty("geocodes", out var geocodes) &&
            geocodes.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in geocodes.EnumerateArray())
            {
                var location = GetString(item, "location");
                var parts = location?.Split(',');
                if (parts is not { Length: 2 })
                    continue;
                result.Add(new CityLocation
                {
                    Name = GetString(item, "district") ?? GetString(item, "city"),
                    Adm1 = GetString(item, "province"),
                    Adm2 = GetString(item, "city"),
                    Country = "中国",
                    Lat = parts[1],
                    Lon = parts[0]
                });
            }
        }
        return new CityLookupResponse { Code = "200", Location = result };
    }

    private async Task<CityLookupResponse> LookupOpenWeatherCityAsync(
        WeatherApiProfile profile,
        string keyword,
        CancellationToken cancellationToken)
    {
        var key = RequireKey(profile);
        var url = BuildUrl("https://api.openweathermap.org/geo/1.0/direct",
            ("q", keyword), ("limit", "5"), ("appid", key));
        using var doc = await GetJsonAsync(url, cancellationToken).ConfigureAwait(false);
        var result = new List<CityLocation>();
        if (doc.RootElement.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in doc.RootElement.EnumerateArray())
            {
                result.Add(new CityLocation
                {
                    Name = GetString(item, "name"),
                    Adm1 = GetString(item, "state"),
                    Country = GetString(item, "country"),
                    Lat = GetDoubleText(item, "lat"),
                    Lon = GetDoubleText(item, "lon")
                });
            }
        }
        return new CityLookupResponse { Code = "200", Location = result };
    }

    private async Task<JsonDocument> GetJsonAsync(string url, CancellationToken cancellationToken)
    {
        using var response = await _http.GetAsync(url, cancellationToken).ConfigureAwait(false);
        var content = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
        {
            var snippet = content.Length > 300 ? content[..300] + "…" : content;
            throw new QWeatherException($"API 请求失败（{(int)response.StatusCode}）：{snippet}", null, response.StatusCode);
        }
        try
        {
            return JsonDocument.Parse(content);
        }
        catch (JsonException ex)
        {
            throw new QWeatherException("解析天气 API 响应失败。", ex);
        }
    }

    private static async Task<T?> TryAsync<T>(Func<Task<T>> factory) where T : class
    {
        try
        {
            return await factory().ConfigureAwait(false);
        }
        catch
        {
            return null;
        }
    }

    private static string RequireKey(WeatherApiProfile profile)
    {
        if (string.IsNullOrWhiteSpace(profile.ApiKey))
            throw new QWeatherAuthException($"API「{profile.Name}」的 API KEY 未填写。");
        return profile.ApiKey.Trim();
    }

    private static void EnsureAmapOk(JsonElement root)
    {
        var status = GetString(root, "status");
        if (status != "1")
        {
            var info = GetString(root, "info") ?? "高德 API 返回错误。";
            throw new QWeatherException($"高德天气：{info}");
        }
    }

    private static JsonElement GetSeniverseFirst(JsonElement root, string property)
    {
        if (root.TryGetProperty("results", out var results) &&
            results.ValueKind == JsonValueKind.Array)
        {
            var first = results.EnumerateArray().FirstOrDefault();
            if (first.ValueKind == JsonValueKind.Object &&
                first.TryGetProperty(property, out var value))
                return value;
        }
        return default;
    }

    private static JsonElement GetFirstArrayObject(JsonElement element, string property)
    {
        if (element.ValueKind == JsonValueKind.Object &&
            element.TryGetProperty(property, out var array) &&
            array.ValueKind == JsonValueKind.Array)
            return array.EnumerateArray().FirstOrDefault();
        return default;
    }

    private static JsonElement GetNested(JsonElement element, params string[] path)
    {
        var current = element;
        foreach (var name in path)
        {
            if (current.ValueKind != JsonValueKind.Object ||
                !current.TryGetProperty(name, out current))
                return default;
        }
        return current;
    }

    private static string? GetString(JsonElement element, string property)
    {
        if (element.ValueKind != JsonValueKind.Object ||
            !element.TryGetProperty(property, out var value) ||
            value.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined)
            return null;
        return value.ValueKind == JsonValueKind.String ? value.GetString() : value.ToString();
    }

    private static double? ParseDouble(string? value) =>
        double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var result) ? result : null;

    private static double? ParseFirstNumber(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return null;
        var chars = value.SkipWhile(c => !char.IsDigit(c) && c != '-')
            .TakeWhile(c => char.IsDigit(c) || c is '.' or '-').ToArray();
        return double.TryParse(new string(chars), NumberStyles.Float, CultureInfo.InvariantCulture, out var result)
            ? result
            : null;
    }

    private static long? GetLong(JsonElement element, string property) =>
        long.TryParse(GetString(element, property), out var result) ? result : null;

    private static string? GetDoubleText(JsonElement element, string property) =>
        GetString(element, property);

    private static ValueUnit? GetNumberUnit(JsonElement element, string property, string unit)
    {
        if (element.ValueKind != JsonValueKind.Object ||
            !element.TryGetProperty(property, out var value) ||
            value.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined)
            return null;

        var number = value.ValueKind == JsonValueKind.Number
            ? value.GetDouble()
            : ParseDouble(value.ToString());
        return number is null ? null : new ValueUnit { Value = number, Unit = unit };
    }

    private static string? UnixToIso(long? seconds) =>
        seconds is long value
            ? DateTimeOffset.FromUnixTimeSeconds(value).ToLocalTime().ToString("O", CultureInfo.InvariantCulture)
            : null;

    private static string BuildUrl(string baseUrl, params (string Key, string? Value)[] query)
    {
        var parts = query
            .Where(x => x.Value is not null)
            .Select(x => $"{Uri.EscapeDataString(x.Key)}={Uri.EscapeDataString(x.Value!)}");
        return $"{baseUrl}?{string.Join("&", parts)}";
    }
}
