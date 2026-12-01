using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Text.Json.Serialization;

namespace ClassIslandWeather.Models;

/// <summary>
/// 组件上显示的天气摘要内容。
/// </summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum WeatherSummaryMode
{
    /// <summary>天气类型和气温。</summary>
    TextAndTemperature,

    /// <summary>仅天气类型。</summary>
    TextOnly,

    /// <summary>仅气温。</summary>
    TemperatureOnly,

    /// <summary>完整信息（天气类型、气温、体感温度、湿度、风速）。</summary>
    Detailed
}

/// <summary>
/// 何种情况下在预警信号旁显示预警类型文字。
/// </summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum WarningTextDisplayMode
{
    /// <summary>始终显示。</summary>
    Always,

    /// <summary>仅当没有对应图标时显示。插件不内置图标，此时以文字代替。</summary>
    OnlyWithoutIcon,

    /// <summary>从不显示。</summary>
    Never
}

/// <summary>
/// 单个天气组件的设置。每个添加到主界面的组件实例互不影响。
/// 与 ClassIsland 内置天气简报组件一致，支持切换显示项：天气类型/气温、湿度、风力、气压、体感温度。
/// </summary>
public class WeatherComponentSettings : INotifyPropertyChanged
{
    private bool _showWeatherInfo = true;
    private int _mainWeatherInfoKind = 0;
    private WeatherSummaryMode _summaryMode = WeatherSummaryMode.TextAndTemperature;
    private bool _showForecast = false;
    private bool _showWarningSignals = true;
    private WarningTextDisplayMode _warningTextMode = WarningTextDisplayMode.OnlyWithoutIcon;
    private bool _showPrecipitationHint = true;
    private bool _blurLongRainCountdown = true;

    /// <summary>显示当前天气信息摘要。</summary>
    public bool ShowWeatherInfo
    {
        get => _showWeatherInfo;
        set => SetProperty(ref _showWeatherInfo, value);
    }

    /// <summary>
    /// 主界面天气信息类型（与 ClassIsland 内置组件对齐）：
    /// 0 - 天气类型/气温
    /// 1 - 湿度
    /// 2 - 风力
    /// 3 - 气压
    /// 4 - 体感温度
    /// 5 - 城市+天气+气温
    /// 6 - 空气质量 / AQI
    /// </summary>
    public int MainWeatherInfoKind
    {
        get => _mainWeatherInfoKind;
        set => SetProperty(ref _mainWeatherInfoKind, value);
    }

    /// <summary>（兼容旧字段）天气摘要包含哪些内容。</summary>
    public WeatherSummaryMode SummaryMode
    {
        get => _summaryMode;
        set => SetProperty(ref _summaryMode, value);
    }

    /// <summary>显示每日预报。</summary>
    public bool ShowForecast
    {
        get => _showForecast;
        set => SetProperty(ref _showForecast, value);
    }

    /// <summary>显示正在生效的天气预警信号。</summary>
    public bool ShowWarningSignals
    {
        get => _showWarningSignals;
        set => SetProperty(ref _showWarningSignals, value);
    }

    /// <summary>预警类型文字的显示时机。</summary>
    public WarningTextDisplayMode WarningTextMode
    {
        get => _warningTextMode;
        set => SetProperty(ref _warningTextMode, value);
    }

    /// <summary>
    /// 预警类型显示模式索引（与 ClassIsland 内置组件 ComboBox SelectedIndex 对应）：
    /// 0 - 不显示
    /// 1 - 仅当没有对应图标时
    /// 2 - 总是显示
    /// </summary>
    [JsonIgnore]
    public int AlertsTitleShowModeIndex
    {
        get => WarningTextMode switch
        {
            WarningTextDisplayMode.Never => 0,
            WarningTextDisplayMode.Always => 2,
            _ => 1
        };
        set
        {
            WarningTextMode = value switch
            {
                0 => WarningTextDisplayMode.Never,
                2 => WarningTextDisplayMode.Always,
                _ => WarningTextDisplayMode.OnlyWithoutIcon
            };
            OnPropertyChanged();
        }
    }

    /// <summary>显示分钟级降水提示（即将开始/结束的倒计时）。</summary>
    public bool ShowPrecipitationHint
    {
        get => _showPrecipitationHint;
        set => SetProperty(ref _showPrecipitationHint, value);
    }

    /// <summary>大于 60 分钟的倒计时是否以 0.5 小时为单位模糊显示。</summary>
    public bool BlurLongRainCountdown
    {
        get => _blurLongRainCountdown;
        set => SetProperty(ref _blurLongRainCountdown, value);
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    private void OnPropertyChanged([CallerMemberName] string? propertyName = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));

    private bool SetProperty<T>(ref T field, T value, [CallerMemberName] string? propertyName = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value))
            return false;
        field = value;
        OnPropertyChanged(propertyName);
        if (propertyName == nameof(WarningTextMode))
            OnPropertyChanged(nameof(AlertsTitleShowModeIndex));
        return true;
    }
}
