using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.Runtime.CompilerServices;
using Avalonia.Controls.Templates;
using Avalonia.Threading;
using ClassIsland.Core.Abstractions.Controls;
using ClassIsland.Core.Abstractions.Services;
using ClassIsland.Core.Attributes;
using ClassIsland.Shared;
using ClassIslandWeather.Models;
using ClassIslandWeather.Services;

namespace ClassIslandWeather.Views.Components;

[ComponentInfo("3F2C9B7A-5D41-4E88-9A3B-6C1D2E5F8A90", "WeatherIsland 天气简报", "\uF465", "显示多提供商天气概况、气象预警和降水倒计时。")]
public partial class WeatherComponent : ComponentBase<WeatherComponentSettings>, INotifyPropertyChanged
{
    private readonly Services.WeatherService _weatherService;
    private readonly PluginSettings _pluginSettings;
    private readonly IWeatherService? _hostWeatherService;
    private string _cityName = string.Empty;
    private string _conditionText = "加载中";
    private string _xiaomiWeatherCode = "99";
    private string _temperatureValue = "--";
    private string _temperatureUnit = "°C";
    private string _humidityValue = "--";
    private string _windSpeedValue = "--";
    private string _windSpeedUnit = "km/h";
    private double _windAngle;
    private string _pressureValue = "--";
    private string _pressureUnit = "hPa";
    private string _feelsLikeValue = "--";
    private string _feelsLikeUnit = "°C";
    private string _airQualityText = "--";
    private string _forecastText = string.Empty;
    private string _rainCapsuleText = string.Empty;
    private string _toolTipText = "正在获取和风天气数据…";
    private PropertyChangedEventHandler? _propertyChanged;

    public WeatherComponent(Services.WeatherService weatherService, PluginSettings pluginSettings)
    {
        _weatherService = weatherService;
        _pluginSettings = pluginSettings;
        _hostWeatherService = IAppHost.TryGetService<IWeatherService>();
        InitializeComponent();
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
    }

    public IDataTemplate? WeatherIconTemplate =>
        WeatherPresentationHelper.ResolveWeatherIconTemplate(_pluginSettings.WeatherIconId);

    public bool HasIconTemplate => WeatherIconTemplate is not null;

    public bool SupportsAirQuality =>
        WeatherProviderCatalog.Supports(_pluginSettings.ActiveProvider, WeatherDataCapability.AirQuality);

    public bool IsKindWeatherTemp =>
        (Settings?.MainWeatherInfoKind ?? 0) == 0 ||
        (Settings?.MainWeatherInfoKind == 6 && !SupportsAirQuality);

    public bool IsKindHumidity => Settings?.MainWeatherInfoKind == 1;

    public bool IsKindWind => Settings?.MainWeatherInfoKind == 2;

    public bool IsKindPressure => Settings?.MainWeatherInfoKind == 3;

    public bool IsKindFeelsLike => Settings?.MainWeatherInfoKind == 4;

    public bool IsKindCityWeatherTemp => Settings?.MainWeatherInfoKind == 5;

    public bool IsKindAirQuality => Settings?.MainWeatherInfoKind == 6 && SupportsAirQuality;

    public string CityName
    {
        get => _cityName;
        set
        {
            if (SetProperty(ref _cityName, value))
                OnPropertyChanged(nameof(HasCityName));
        }
    }

    public bool HasCityName => !string.IsNullOrWhiteSpace(_cityName);

    public string ConditionText
    {
        get => _conditionText;
        set => SetProperty(ref _conditionText, value);
    }

    public string XiaomiWeatherCode
    {
        get => _xiaomiWeatherCode;
        set => SetProperty(ref _xiaomiWeatherCode, value);
    }

    public string TemperatureValue
    {
        get => _temperatureValue;
        set => SetProperty(ref _temperatureValue, value);
    }

    public string TemperatureUnit
    {
        get => _temperatureUnit;
        set => SetProperty(ref _temperatureUnit, value);
    }

    public string HumidityValue
    {
        get => _humidityValue;
        set => SetProperty(ref _humidityValue, value);
    }

    public string WindSpeedValue
    {
        get => _windSpeedValue;
        set => SetProperty(ref _windSpeedValue, value);
    }

    public string WindSpeedUnit
    {
        get => _windSpeedUnit;
        set => SetProperty(ref _windSpeedUnit, value);
    }

    public double WindAngle
    {
        get => _windAngle;
        set => SetProperty(ref _windAngle, value);
    }

    public string PressureValue
    {
        get => _pressureValue;
        set => SetProperty(ref _pressureValue, value);
    }

    public string PressureUnit
    {
        get => _pressureUnit;
        set => SetProperty(ref _pressureUnit, value);
    }

    public string FeelsLikeValue
    {
        get => _feelsLikeValue;
        set => SetProperty(ref _feelsLikeValue, value);
    }

    public string FeelsLikeUnit
    {
        get => _feelsLikeUnit;
        set => SetProperty(ref _feelsLikeUnit, value);
    }

    public string AirQualityText
    {
        get => _airQualityText;
        set => SetProperty(ref _airQualityText, value);
    }

    public string ForecastText
    {
        get => _forecastText;
        set
        {
            if (SetProperty(ref _forecastText, value))
                OnPropertyChanged(nameof(HasForecastText));
        }
    }

    public bool HasForecastText => !string.IsNullOrWhiteSpace(_forecastText);

    public ObservableCollection<WeatherAlertChipItem> AlertChips { get; } = new();

    public bool HasAlertChips => AlertChips.Count > 0;

    public string RainCapsuleText
    {
        get => _rainCapsuleText;
        set
        {
            if (SetProperty(ref _rainCapsuleText, value))
                OnPropertyChanged(nameof(HasRainCapsule));
        }
    }

    public bool HasRainCapsule => !string.IsNullOrWhiteSpace(_rainCapsuleText);

    public string ToolTipText
    {
        get => _toolTipText;
        set => SetProperty(ref _toolTipText, value);
    }

    event PropertyChangedEventHandler? INotifyPropertyChanged.PropertyChanged
    {
        add => _propertyChanged += value;
        remove => _propertyChanged -= value;
    }

    private void OnUnloaded(object? sender, EventArgs e)
    {
        _weatherService.Updated -= OnWeatherUpdated;
        _weatherService.RemoveOptionalDataSubscriber(this);
        _pluginSettings.PropertyChanged -= OnPluginSettingsChanged;

        if (_hostWeatherService is not null)
            _hostWeatherService.PropertyChanged -= OnHostWeatherServicePropertyChanged;

        var settings = Settings;
        if (settings is not null)
            settings.PropertyChanged -= OnComponentSettingsChanged;
    }

    private void OnLoaded(object? sender, EventArgs e)
    {
        _weatherService.Updated += OnWeatherUpdated;
        _pluginSettings.PropertyChanged += OnPluginSettingsChanged;

        if (_hostWeatherService is not null)
            _hostWeatherService.PropertyChanged += OnHostWeatherServicePropertyChanged;

        var settings = Settings;
        if (settings is not null)
        {
            settings.PropertyChanged += OnComponentSettingsChanged;
            UpdateOptionalDataRequests();
        }

        RaiseKindProperties();
        OnPropertyChanged(nameof(WeatherIconTemplate));
        OnPropertyChanged(nameof(HasIconTemplate));

        var snapshot = _weatherService.Current;
        if (snapshot is not null)
            Apply(snapshot);
    }

    private void OnPluginSettingsChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is not (nameof(PluginSettings.WeatherIconId) or
            nameof(PluginSettings.ActiveProvider) or
            nameof(PluginSettings.BlockedAlertKeywords) or
            nameof(PluginSettings.BlockBlueAlerts) or
            nameof(PluginSettings.BlockYellowAlerts) or
            nameof(PluginSettings.BlockOrangeAlerts) or
            nameof(PluginSettings.BlockRedAlerts)))
            return;

        Dispatcher.UIThread.Post(() =>
        {
            OnPropertyChanged(nameof(WeatherIconTemplate));
            OnPropertyChanged(nameof(HasIconTemplate));
            RaiseKindProperties();
            UpdateOptionalDataRequests();
            var settings = Settings;
            if (settings?.MainWeatherInfoKind == 6 && !SupportsAirQuality)
                settings.MainWeatherInfoKind = 0;
            var snapshot = _weatherService.Current;
            if (snapshot is not null)
                Apply(snapshot);
        });
    }

    private void OnHostWeatherServicePropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        OnPropertyChanged(nameof(WeatherIconTemplate));
        OnPropertyChanged(nameof(HasIconTemplate));
    }

    private void OnComponentSettingsChanged(object? sender, PropertyChangedEventArgs e)
    {
        RaiseKindProperties();
        UpdateOptionalDataRequests();
        var snapshot = _weatherService.Current;
        if (snapshot is not null)
            Apply(snapshot);
    }

    private void RaiseKindProperties()
    {
        OnPropertyChanged(nameof(IsKindWeatherTemp));
        OnPropertyChanged(nameof(IsKindHumidity));
        OnPropertyChanged(nameof(IsKindWind));
        OnPropertyChanged(nameof(IsKindPressure));
        OnPropertyChanged(nameof(IsKindFeelsLike));
        OnPropertyChanged(nameof(IsKindCityWeatherTemp));
        OnPropertyChanged(nameof(IsKindAirQuality));
    }

    private void UpdateOptionalDataRequests()
    {
        var settings = Settings;
        if (settings is null)
            return;
        var provider = WeatherProviderCatalog.Get(_pluginSettings.ActiveProvider);
        _weatherService.SetOptionalDataRequests(
            this,
            settings.ShowWarningSignals && provider.Capabilities.HasFlag(WeatherDataCapability.Alerts),
            settings.ShowPrecipitationHint && provider.Capabilities.HasFlag(WeatherDataCapability.Minutely),
            settings.MainWeatherInfoKind == 6 && provider.Capabilities.HasFlag(WeatherDataCapability.AirQuality));
    }

    private void OnWeatherUpdated(object? sender, WeatherSnapshot snapshot) =>
        Dispatcher.UIThread.Post(() => Apply(snapshot));

    private void Apply(WeatherSnapshot snapshot)
    {
        var settings = Settings;
        var current = snapshot.Current;

        CityName = snapshot.CityName ?? string.Empty;
        ConditionText = current?.Condition?.Text ?? (snapshot.IsSuccess ? "未知" : "获取失败");
        XiaomiWeatherCode = WeatherPresentationHelper.MapToXiaomiWeatherCode(current?.Condition);

        TemperatureValue = WeatherPresentationHelper.FormatNumberOnly(current?.Temperature);
        TemperatureUnit = WeatherPresentationHelper.FormatUnitOnly(current?.Temperature, "°C");

        HumidityValue = current?.Humidity is double humidity
            ? (humidity * 100.0).ToString("0", CultureInfo.CurrentCulture)
            : "--";

        WindSpeedValue = WeatherPresentationHelper.FormatNumberOnly(current?.Wind?.Speed);
        WindSpeedUnit = WeatherPresentationHelper.FormatUnitOnly(current?.Wind?.Speed, "km/h");
        WindAngle = current?.Wind?.Direction?.Degree is int degree
            ? (degree + 180.0) % 360.0
            : 0.0;

        PressureValue = WeatherPresentationHelper.FormatNumberOnly(current?.Pressure);
        PressureUnit = WeatherPresentationHelper.FormatUnitOnly(current?.Pressure, "hPa");

        FeelsLikeValue = WeatherPresentationHelper.FormatNumberOnly(current?.FeelsLike);
        FeelsLikeUnit = WeatherPresentationHelper.FormatUnitOnly(current?.FeelsLike, "°C");

        var provider = WeatherProviderCatalog.Get(_pluginSettings.ActiveProvider);
        var supportsAirQuality = provider.Capabilities.HasFlag(WeatherDataCapability.AirQuality);
        var supportsForecast = provider.Capabilities.HasFlag(WeatherDataCapability.Daily);
        var supportsAlerts = provider.Capabilities.HasFlag(WeatherDataCapability.Alerts);
        var supportsMinutely = provider.Capabilities.HasFlag(WeatherDataCapability.Minutely);

        var airQuality = snapshot.AirQuality;
        AirQualityText = supportsAirQuality && !string.IsNullOrWhiteSpace(airQuality?.Aqi)
            ? $"AQI {airQuality!.Aqi}{(string.IsNullOrWhiteSpace(airQuality.Category) ? string.Empty : $" · {airQuality.Category}")}"
            : string.Empty;

        ForecastText = settings?.ShowForecast == true && supportsForecast
            ? string.Join(" · ", WeatherPresentationHelper.BuildForecastLines(snapshot))
            : string.Empty;

        AlertChips.Clear();
        if (supportsAlerts)
        {
            foreach (var chip in WeatherPresentationHelper.BuildAlertChips(snapshot, settings, _pluginSettings))
                AlertChips.Add(chip);
        }
        OnPropertyChanged(nameof(HasAlertChips));

        if (supportsMinutely && settings?.ShowPrecipitationHint == true)
        {
            var rainMinutes = WeatherPresentationHelper.CalculateRainRemainingMinutes(snapshot);
            RainCapsuleText = WeatherPresentationHelper.FormatRainCapsuleText(
                rainMinutes,
                settings.BlurLongRainCountdown);
        }
        else
        {
            RainCapsuleText = string.Empty;
        }

        var tipLines = new List<string>();
        if (!string.IsNullOrWhiteSpace(snapshot.CityName))
            tipLines.Add($"城市：{snapshot.CityName}");
        if (!string.IsNullOrWhiteSpace(snapshot.ApiProfileName))
        {
            var latency = snapshot.ApiLatencyMs > 0 ? $"（{snapshot.ApiLatencyMs:0} ms）" : string.Empty;
            tipLines.Add($"API：{snapshot.ApiProfileName}{latency}");
        }
        if (current is not null)
        {
            tipLines.Add($"天气：{ConditionText} {TemperatureValue}{TemperatureUnit}");
            if (current.FeelsLike is not null)
                tipLines.Add($"体感：{WeatherPresentationHelper.FormatValue(current.FeelsLike)}");
            if (current.Humidity is double hum)
                tipLines.Add($"湿度：{hum * 100:0}%");
            if (current.Wind?.Speed is not null)
                tipLines.Add($"风力：{WeatherPresentationHelper.FormatValue(current.Wind.Speed)}");
            if (current.Pressure is not null)
                tipLines.Add($"气压：{WeatherPresentationHelper.FormatValue(current.Pressure)}");
        }
        if (supportsAirQuality && !string.IsNullOrWhiteSpace(snapshot.AirQuality?.Aqi))
            tipLines.Add($"空气质量：{snapshot.AirQuality!.Aqi}" +
                         (string.IsNullOrWhiteSpace(snapshot.AirQuality.Category)
                             ? string.Empty
                             : $"（{snapshot.AirQuality.Category}）"));

        var forecastLines = WeatherPresentationHelper.BuildForecastLines(snapshot).ToList();
        if (supportsForecast && forecastLines.Count > 0)
            tipLines.Add("预报：" + string.Join(" / ", forecastLines));

        tipLines.Add(snapshot.IsSuccess
            ? $"更新于 {snapshot.UpdatedAt.LocalDateTime:HH:mm:ss}"
            : $"获取失败：{snapshot.ErrorMessage}");

        var attributions = current?.Metadata?.Attributions;
        if (attributions is { Count: > 0 })
            tipLines.Add("来源：" + string.Join(" · ", attributions));

        ToolTipText = string.Join("\n", tipLines);
    }

    private void OnPropertyChanged([CallerMemberName] string? propertyName = null) =>
        _propertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));

    private bool SetProperty<T>(ref T field, T value, [CallerMemberName] string? propertyName = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value))
            return false;
        field = value;
        OnPropertyChanged(propertyName);
        return true;
    }
}
