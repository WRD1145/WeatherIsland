using System.ComponentModel;
using ClassIsland.Core.Abstractions.Controls;
using ClassIslandWeather.Models;

namespace ClassIslandWeather.Views.Components;

/// <summary>
/// 天气组件的组件设置控件。每个主界面组件实例拥有独立的设置对象。
/// 同时根据当前提供商能力隐藏其不支持的数据项。
/// </summary>
public partial class WeatherComponentSettingsControl : ComponentBase<WeatherComponentSettings>, INotifyPropertyChanged
{
    private readonly PluginSettings _settings;
    private PropertyChangedEventHandler? _propertyChanged;

    public WeatherComponentSettingsControl(PluginSettings settings)
    {
        _settings = settings;
        InitializeComponent();
        _settings.PropertyChanged += OnPluginSettingsChanged;
    }

    event PropertyChangedEventHandler? INotifyPropertyChanged.PropertyChanged
    {
        add => _propertyChanged += value;
        remove => _propertyChanged -= value;
    }

    public bool SupportsForecast =>
        WeatherProviderCatalog.Supports(_settings.ActiveProvider, WeatherDataCapability.Daily);

    public bool SupportsAlerts =>
        WeatherProviderCatalog.Supports(_settings.ActiveProvider, WeatherDataCapability.Alerts);

    public bool SupportsMinutely =>
        WeatherProviderCatalog.Supports(_settings.ActiveProvider, WeatherDataCapability.Minutely);

    public bool SupportsAirQuality =>
        WeatherProviderCatalog.Supports(_settings.ActiveProvider, WeatherDataCapability.AirQuality);

    public IReadOnlyList<string> SummaryModes { get; } = new[]
    {
        "天气类型/气温",
        "仅天气类型",
        "仅气温",
        "完整信息（含体感/湿度/风速）"
    };

    public IReadOnlyList<string> WarningTextModes { get; } = new[]
    {
        "始终显示",
        "仅当没有对应图标时",
        "从不显示"
    };

    public string SummaryModeText
    {
        get => Settings?.SummaryMode switch
        {
            WeatherSummaryMode.TextOnly => SummaryModes[1],
            WeatherSummaryMode.TemperatureOnly => SummaryModes[2],
            WeatherSummaryMode.Detailed => SummaryModes[3],
            _ => SummaryModes[0]
        };
        set
        {
            var settings = Settings;
            if (settings is null || value is null)
                return;
            settings.SummaryMode = value switch
            {
                _ when value == SummaryModes[1] => WeatherSummaryMode.TextOnly,
                _ when value == SummaryModes[2] => WeatherSummaryMode.TemperatureOnly,
                _ when value == SummaryModes[3] => WeatherSummaryMode.Detailed,
                _ => WeatherSummaryMode.TextAndTemperature
            };
        }
    }

    public string WarningTextModeText
    {
        get => Settings?.WarningTextMode switch
        {
            WarningTextDisplayMode.Always => WarningTextModes[0],
            WarningTextDisplayMode.Never => WarningTextModes[2],
            _ => WarningTextModes[1]
        };
        set
        {
            var settings = Settings;
            if (settings is null || value is null)
                return;
            settings.WarningTextMode = value switch
            {
                _ when value == WarningTextModes[0] => WarningTextDisplayMode.Always,
                _ when value == WarningTextModes[2] => WarningTextDisplayMode.Never,
                _ => WarningTextDisplayMode.OnlyWithoutIcon
            };
        }
    }

    private void OnPluginSettingsChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(PluginSettings.ActiveProvider))
            return;
        OnPropertyChanged(nameof(SupportsForecast));
        OnPropertyChanged(nameof(SupportsAlerts));
        OnPropertyChanged(nameof(SupportsMinutely));
        OnPropertyChanged(nameof(SupportsAirQuality));
    }

    private void OnPropertyChanged(string? propertyName) =>
        _propertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
}
