using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Globalization;
using System.Runtime.CompilerServices;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Interactivity;
using Avalonia.Threading;
using ClassIsland.Core.Abstractions.Controls;
using ClassIsland.Core.Abstractions.Services;
using ClassIsland.Core.Attributes;
using ClassIsland.Shared;
using ClassIslandWeather.Models;
using ClassIslandWeather.Services;

namespace ClassIslandWeather.Views.SettingsPages;

[SettingsPageInfo("classisland.weather.settings", "WeatherIsland", "\uE9B0", "\uE9B0")]
public partial class QWeatherSettingsPage : SettingsPageBase, INotifyPropertyChanged
{
    private readonly WeatherProviderClient _client;
    private readonly ApiReachabilityTester _reachabilityTester;
    private readonly Services.WeatherService _weatherService;
    private readonly IWeatherService? _hostWeatherService;
    private string _searchStatus = string.Empty;
    private string _apiManagementStatus = string.Empty;
    private string _searchKeyword = string.Empty;
    private bool _isRefreshingWeather;
    private bool _isTestingApis;
    private bool _isTestingReachability;
    private WeatherApiProfile? _selectedApiProfile;
    private readonly ObservableCollection<WeatherApiProfile> _visibleApiProfiles = new();
    private string _previewXiaomiCode = "99";
    private string _previewCondition = "--";
    private string _previewTemperatureValue = "--";
    private string _previewTemperatureUnit = "°C";
    private string _previewHumidityValue = "--";
    private string _previewFeelsLikeValue = "--";
    private string _previewFeelsLikeUnit = "°C";
    private string _previewWindSpeedValue = "--";
    private string _previewWindSpeedUnit = "km/h";
    private string _previewStatusText = "尚未刷新";
    private PropertyChangedEventHandler? _propertyChanged;

    public QWeatherSettingsPage(Plugin plugin, WeatherProviderClient client, Services.WeatherService weatherService, ApiReachabilityTester reachabilityTester)
    {
        Settings = plugin.Settings;
        Settings.ApiProfiles ??= new();
        _client = client;
        _weatherService = weatherService;
        _reachabilityTester = reachabilityTester;
        _hostWeatherService = IAppHost.TryGetService<IWeatherService>();
        InitializeComponent();
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
    }

    public PluginSettings Settings { get; }

    public IReadOnlyList<WeatherIconPackOption> IconPackOptions => WeatherPresentationHelper.IconPackOptions;

    public IDataTemplate? WeatherIconTemplate =>
        WeatherPresentationHelper.ResolveWeatherIconTemplate(Settings.WeatherIconId);

    public bool HasIconTemplate => WeatherIconTemplate is not null;

    public ObservableCollection<WeatherApiProfile> VisibleApiProfiles => _visibleApiProfiles;

    public IReadOnlyList<WeatherProviderInfo> ProviderOptions => WeatherProviderCatalog.All;

    public WeatherProviderInfo ActiveProviderInfo
    {
        get => WeatherProviderCatalog.Get(Settings.ActiveProvider);
        set
        {
            if (value is null || Settings.ActiveProvider == value.Kind)
                return;
            Settings.ActiveProvider = value.Kind;
            RefreshVisibleProfiles();
            SelectActiveProviderProfile();
            RaiseProviderProperties();
        }
    }

    public bool IsQWeatherProvider => Settings.ActiveProvider == WeatherProviderKind.QWeather;

    public bool IsSelectedQWeatherProfile => SelectedApiProfile?.ProviderKind == WeatherProviderKind.QWeather;

    public string SelectedProviderName => SelectedApiProfile?.ProviderName ?? string.Empty;

    public bool CanUseSelectedProvider =>
        SelectedApiProfile is not null && SelectedApiProfile.ProviderKind != Settings.ActiveProvider;

    public bool SupportsForecast => WeatherProviderCatalog.Supports(Settings.ActiveProvider, WeatherDataCapability.Daily);

    public bool SupportsAlerts => WeatherProviderCatalog.Supports(Settings.ActiveProvider, WeatherDataCapability.Alerts);

    public bool SupportsMinutely => WeatherProviderCatalog.Supports(Settings.ActiveProvider, WeatherDataCapability.Minutely);

    public bool SupportsCitySearch => ActiveProviderInfo.SupportsCitySearch;

    public string ActiveProviderDescription => ActiveProviderInfo.Description;

    public string ActiveProviderCapabilities => ActiveProviderInfo.CapabilityText;

    public WeatherApiProfile? SelectedApiProfile
    {
        get => _selectedApiProfile;
        set
        {
            if (SetProperty(ref _selectedApiProfile, value))
            {
                OnPropertyChanged(nameof(SelectedAuthModeText));
                OnPropertyChanged(nameof(IsSelectedJwtMode));
                OnPropertyChanged(nameof(IsSelectedApiKeyMode));
                OnPropertyChanged(nameof(IsSelectedQWeatherProfile));
                OnPropertyChanged(nameof(SelectedProviderName));
                OnPropertyChanged(nameof(CanUseSelectedProvider));
                OnPropertyChanged(nameof(ShowApiKeyField));
            }
        }
    }

    public IReadOnlyList<string> AuthModes { get; } = new[] { "JWT", "API KEY" };

    public IReadOnlyList<string> ApiSortModes { get; } = new[] { "手动优先级", "延迟优先（同一提供商）" };

    public string ApiSortModeText
    {
        get => Settings.ApiSortMode == WeatherApiSortMode.Smart
            ? ApiSortModes[1]
            : ApiSortModes[0];
        set
        {
            Settings.ApiSortMode = value == ApiSortModes[1]
                ? WeatherApiSortMode.Smart
                : WeatherApiSortMode.Priority;
            OnPropertyChanged();
        }
    }

    public string ApiManagementStatus
    {
        get => _apiManagementStatus;
        set => SetProperty(ref _apiManagementStatus, value);
    }

    public bool IsSelectedJwtMode => IsSelectedQWeatherProfile && SelectedApiProfile?.AuthMode == QWeatherAuthMode.Jwt;

    public bool IsSelectedApiKeyMode => !IsSelectedQWeatherProfile || SelectedApiProfile?.AuthMode == QWeatherAuthMode.ApiKey;

    public bool ShowApiKeyField =>
        SelectedApiProfile is { } profile &&
        WeatherProviderCatalog.Get(profile.ProviderKind).RequiresApiKey &&
        (!IsSelectedQWeatherProfile || profile.AuthMode == QWeatherAuthMode.ApiKey);

    public string SelectedAuthModeText
    {
        get => IsSelectedJwtMode ? "JWT" : "API KEY";
        set
        {
            var profile = SelectedApiProfile;
            if (!IsSelectedQWeatherProfile || profile is null)
                return;
            profile.AuthMode = value == "JWT" ? QWeatherAuthMode.Jwt : QWeatherAuthMode.ApiKey;
            OnPropertyChanged(nameof(SelectedAuthModeText));
            OnPropertyChanged(nameof(IsSelectedJwtMode));
            OnPropertyChanged(nameof(IsSelectedApiKeyMode));
            OnPropertyChanged(nameof(ShowApiKeyField));
        }
    }

    public ObservableCollection<CityLocation> SearchResults { get; } = new();

    public string SearchKeyword
    {
        get => _searchKeyword;
        set => SetProperty(ref _searchKeyword, value);
    }

    public string CurrentCityText => string.IsNullOrWhiteSpace(Settings.CityName)
        ? $"当前城市：未设置（{Settings.Latitude}, {Settings.Longitude}）"
        : $"当前城市：{Settings.CityName}（{Settings.Latitude}, {Settings.Longitude}）";

    public bool HasSearchResults => SearchResults.Count > 0;

    public bool HasSearchFeedback => !string.IsNullOrWhiteSpace(_searchStatus) || SearchResults.Count > 0;

    public string SearchStatus
    {
        get => _searchStatus;
        set
        {
            if (_searchStatus == value)
                return;
            _searchStatus = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(HasSearchFeedback));
        }
    }

    public bool IsRefreshingWeather
    {
        get => _isRefreshingWeather;
        set => SetProperty(ref _isRefreshingWeather, value);
    }

    public bool IsTestingApis
    {
        get => _isTestingApis;
        set
        {
            if (SetProperty(ref _isTestingApis, value))
                OnPropertyChanged(nameof(IsAnySpeedTestRunning));
        }
    }

    public bool IsAnySpeedTestRunning => IsTestingApis || IsTestingReachability;

    public bool IsTestingReachability
    {
        get => _isTestingReachability;
        set
        {
            if (SetProperty(ref _isTestingReachability, value))
                OnPropertyChanged(nameof(IsAnySpeedTestRunning));
        }
    }

    public ObservableCollection<ProviderReachabilityResult> ReachabilityResults { get; } = new();

    public bool HasReachabilityResults => ReachabilityResults.Count > 0;

    public string PreviewXiaomiCode
    {
        get => _previewXiaomiCode;
        set => SetProperty(ref _previewXiaomiCode, value);
    }

    public string PreviewCondition
    {
        get => _previewCondition;
        set => SetProperty(ref _previewCondition, value);
    }

    public string PreviewTemperatureValue
    {
        get => _previewTemperatureValue;
        set => SetProperty(ref _previewTemperatureValue, value);
    }

    public string PreviewTemperatureUnit
    {
        get => _previewTemperatureUnit;
        set => SetProperty(ref _previewTemperatureUnit, value);
    }

    public string PreviewHumidityValue
    {
        get => _previewHumidityValue;
        set => SetProperty(ref _previewHumidityValue, value);
    }

    public string PreviewFeelsLikeValue
    {
        get => _previewFeelsLikeValue;
        set => SetProperty(ref _previewFeelsLikeValue, value);
    }

    public string PreviewFeelsLikeUnit
    {
        get => _previewFeelsLikeUnit;
        set => SetProperty(ref _previewFeelsLikeUnit, value);
    }

    public string PreviewWindSpeedValue
    {
        get => _previewWindSpeedValue;
        set => SetProperty(ref _previewWindSpeedValue, value);
    }

    public string PreviewWindSpeedUnit
    {
        get => _previewWindSpeedUnit;
        set => SetProperty(ref _previewWindSpeedUnit, value);
    }

    public string PreviewStatusText
    {
        get => _previewStatusText;
        set => SetProperty(ref _previewStatusText, value);
    }

    public ObservableCollection<WeatherAlertChipItem> PreviewAlerts { get; } = new();

    public bool HasPreviewAlerts => PreviewAlerts.Count > 0;

    event PropertyChangedEventHandler? INotifyPropertyChanged.PropertyChanged
    {
        add => _propertyChanged += value;
        remove => _propertyChanged -= value;
    }

    private void OnLoaded(object? sender, EventArgs e)
    {
        Settings.PropertyChanged += OnSettingsPropertyChanged;
        Settings.ApiProfiles.CollectionChanged += OnApiProfilesChanged;
        _weatherService.Updated += OnWeatherUpdated;

        if (_hostWeatherService is not null)
            _hostWeatherService.PropertyChanged += OnHostWeatherServicePropertyChanged;

        RefreshVisibleProfiles();

        if (_weatherService.Current is not null)
            ApplyPreview(_weatherService.Current);
    }

    private void OnUnloaded(object? sender, EventArgs e)
    {
        Settings.PropertyChanged -= OnSettingsPropertyChanged;
        Settings.ApiProfiles.CollectionChanged -= OnApiProfilesChanged;
        _weatherService.Updated -= OnWeatherUpdated;

        if (_hostWeatherService is not null)
            _hostWeatherService.PropertyChanged -= OnHostWeatherServicePropertyChanged;
    }

    private void OnApiProfilesChanged(object? sender, NotifyCollectionChangedEventArgs e) =>
        RefreshVisibleProfiles();

    public bool HasApiProfiles => VisibleApiProfiles.Count > 0;

    private void RefreshVisibleProfiles()
    {
        var selected = SelectedApiProfile;
        IEnumerable<WeatherApiProfile> ordered = Settings.ApiSortMode == WeatherApiSortMode.Priority
            ? Settings.ApiProfiles.OrderBy(p => p.Priority).ThenBy(p => p.ProviderKind).ThenBy(p => p.Name)
            : Settings.ApiProfiles
                .OrderBy(p => p.ConsecutiveFailures)
                .ThenBy(p => p.AverageLatencyMs > 0 ? p.AverageLatencyMs : double.MaxValue)
                .ThenBy(p => p.ProviderKind)
                .ThenBy(p => p.Priority);
        _visibleApiProfiles.Clear();
        foreach (var profile in ordered)
            _visibleApiProfiles.Add(profile);

        SelectedApiProfile = selected is not null && _visibleApiProfiles.Contains(selected)
            ? selected
            : _visibleApiProfiles.FirstOrDefault();
        OnPropertyChanged(nameof(HasApiProfiles));
    }

    private void SelectActiveProviderProfile()
    {
        if (SelectedApiProfile?.ProviderKind == Settings.ActiveProvider)
            return;
        SelectedApiProfile = VisibleApiProfiles.FirstOrDefault(p => p.ProviderKind == Settings.ActiveProvider);
    }

    private void RaiseProviderProperties()
    {
        OnPropertyChanged(nameof(ActiveProviderInfo));
        OnPropertyChanged(nameof(IsQWeatherProvider));
        OnPropertyChanged(nameof(SupportsForecast));
        OnPropertyChanged(nameof(SupportsAlerts));
        OnPropertyChanged(nameof(SupportsMinutely));
        OnPropertyChanged(nameof(SupportsCitySearch));
        OnPropertyChanged(nameof(ActiveProviderDescription));
        OnPropertyChanged(nameof(ActiveProviderCapabilities));
        OnPropertyChanged(nameof(IsSelectedJwtMode));
        OnPropertyChanged(nameof(IsSelectedApiKeyMode));
        OnPropertyChanged(nameof(ShowApiKeyField));
    }

    private void OnHostWeatherServicePropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        OnPropertyChanged(nameof(WeatherIconTemplate));
        OnPropertyChanged(nameof(HasIconTemplate));
    }

    private void OnSettingsPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(PluginSettings.ActiveProvider))
        {
            RefreshVisibleProfiles();
            SelectActiveProviderProfile();
            RaiseProviderProperties();
            OnPropertyChanged(nameof(CanUseSelectedProvider));
            if (_weatherService.Current is { } snapshot)
                ApplyPreview(snapshot);
        }
        else if (e.PropertyName == nameof(PluginSettings.WeatherIconId))
        {
            OnPropertyChanged(nameof(WeatherIconTemplate));
            OnPropertyChanged(nameof(HasIconTemplate));
        }
        else if (e.PropertyName == nameof(PluginSettings.ApiSortMode))
        {
            OnPropertyChanged(nameof(ApiSortModeText));
            RefreshVisibleProfiles();
        }
        else if (e.PropertyName is nameof(PluginSettings.BlockedAlertKeywords) or
                 nameof(PluginSettings.BlockBlueAlerts) or
                 nameof(PluginSettings.BlockYellowAlerts) or
                 nameof(PluginSettings.BlockOrangeAlerts) or
                 nameof(PluginSettings.BlockRedAlerts))
        {
            if (_weatherService.Current is { } snapshot)
                ApplyPreview(snapshot);
        }
        else if (e.PropertyName is nameof(PluginSettings.CityName) or
                 nameof(PluginSettings.Latitude) or
                 nameof(PluginSettings.Longitude))
        {
            OnPropertyChanged(nameof(CurrentCityText));
        }
    }

    private void OnWeatherUpdated(object? sender, WeatherSnapshot snapshot) =>
        Dispatcher.UIThread.Post(() => ApplyPreview(snapshot));

    private void ApplyPreview(WeatherSnapshot snapshot)
    {
        var current = snapshot.Current;
        PreviewXiaomiCode = WeatherPresentationHelper.MapToXiaomiWeatherCode(current?.Condition);
        PreviewCondition = current?.Condition?.Text ?? "--";
        PreviewTemperatureValue = WeatherPresentationHelper.FormatNumberOnly(current?.Temperature);
        PreviewTemperatureUnit = WeatherPresentationHelper.FormatUnitOnly(current?.Temperature, "°C");
        PreviewHumidityValue = current?.Humidity is double h
            ? (h * 100.0).ToString("0", CultureInfo.CurrentCulture)
            : "--";
        PreviewFeelsLikeValue = WeatherPresentationHelper.FormatNumberOnly(current?.FeelsLike);
        PreviewFeelsLikeUnit = WeatherPresentationHelper.FormatUnitOnly(current?.FeelsLike, "°C");
        PreviewWindSpeedValue = WeatherPresentationHelper.FormatNumberOnly(current?.Wind?.Speed);
        PreviewWindSpeedUnit = WeatherPresentationHelper.FormatUnitOnly(current?.Wind?.Speed, "km/h");

        PreviewStatusText = snapshot.IsSuccess
            ? $"{snapshot.CityName} · {snapshot.ApiProfileName ?? "API"} · {snapshot.ApiLatencyMs:0}ms · 更新于 {snapshot.UpdatedAt.LocalDateTime:HH:mm}"
            : $"获取失败：{snapshot.ErrorMessage}";

        PreviewAlerts.Clear();
        if (SupportsAlerts)
        {
            var previewSettings = new WeatherComponentSettings
            {
                ShowWarningSignals = true,
                WarningTextMode = WarningTextDisplayMode.Always
            };
            foreach (var alert in WeatherPresentationHelper.BuildAlertChips(snapshot, previewSettings, Settings))
                PreviewAlerts.Add(alert);
        }
        OnPropertyChanged(nameof(HasPreviewAlerts));
    }

    private async void RefreshWeatherButton_Click(object? sender, RoutedEventArgs e)
    {
        if (IsRefreshingWeather)
            return;
        IsRefreshingWeather = true;
        try
        {
            await _weatherService.RefreshAsync();
        }
        finally
        {
            IsRefreshingWeather = false;
        }
    }

    private void AddApiProfile_Click(object? sender, RoutedEventArgs e)
    {
        var info = ActiveProviderInfo;
        var profile = new WeatherApiProfile
        {
            Name = $"{info.Name} API {Settings.ApiProfiles.Count(x => x.ProviderKind == Settings.ActiveProvider) + 1}",
            ProviderKind = Settings.ActiveProvider,
            AuthMode = info.SupportsJwt ? QWeatherAuthMode.Jwt : QWeatherAuthMode.ApiKey,
            Priority = Settings.ApiProfiles
                .Where(x => x.ProviderKind == Settings.ActiveProvider)
                .Select(x => x.Priority)
                .DefaultIfEmpty(0)
                .Max() + 10,
            IsEnabled = true
        };
        Settings.ApiProfiles.Add(profile);
        SelectedApiProfile = profile;
        ApiManagementStatus = "已添加新的 API，请填写 API Host 与凭据。";
    }

    private void RemoveApiProfile_Click(object? sender, RoutedEventArgs e)
    {
        var profile = SelectedApiProfile;
        if (profile is null)
            return;
        if (Settings.ApiProfiles.Count <= 1)
        {
            ApiManagementStatus = "至少保留一个 API。";
            return;
        }

        var index = VisibleApiProfiles.IndexOf(profile);
        Settings.ApiProfiles.Remove(profile);
        SelectedApiProfile = VisibleApiProfiles.ElementAtOrDefault(Math.Max(0, index - 1));
        ApiManagementStatus = $"已删除 API「{profile.Name}」。";
    }

    private void MoveApiProfileUp_Click(object? sender, RoutedEventArgs e) => MoveApiProfile(-1);

    private void MoveApiProfileDown_Click(object? sender, RoutedEventArgs e) => MoveApiProfile(1);

    private void MoveApiProfile(int delta)
    {
        var profile = SelectedApiProfile;
        if (profile is null)
            return;
        var index = VisibleApiProfiles.IndexOf(profile);
        var target = index + delta;
        if (index < 0 || target < 0 || target >= VisibleApiProfiles.Count)
            return;

        var other = VisibleApiProfiles[target];
        (profile.Priority, other.Priority) = (other.Priority, profile.Priority);
        RefreshVisibleProfiles();
        SelectedApiProfile = profile;
        ApiManagementStatus = "已调整 API 顺序，优先级数值已同步交换。";
    }

    private async void TestReachability_Click(object? sender, RoutedEventArgs e)
    {
        if (IsTestingReachability)
            return;
        IsTestingReachability = true;
        ApiManagementStatus = "正在执行无认证连通性测速…";
        try
        {
            var results = await _reachabilityTester.TestAllProvidersAsync();
            ReachabilityResults.Clear();
            foreach (var result in results)
                ReachabilityResults.Add(result);
            OnPropertyChanged(nameof(HasReachabilityResults));
            var reachable = results.Count(x => x.IsReachable);
            ApiManagementStatus = $"无认证测速完成：{reachable}/{results.Count} 个提供商可达。";
        }
        catch (Exception ex)
        {
            ApiManagementStatus = $"无认证测速失败：{ex.Message}";
        }
        finally
        {
            IsTestingReachability = false;
        }
    }

    private async void TestAllApis_Click(object? sender, RoutedEventArgs e)
    {
        if (IsTestingApis)
            return;
        IsTestingApis = true;
        ApiManagementStatus = "正在测速所有提供商的已启用 API…";
        try
        {
            var results = await _weatherService.TestAllApisAsync();
            RefreshVisibleProfiles();
            var fastest = results.FirstOrDefault(x => x.AverageLatencyMs > 0);
            ApiManagementStatus = fastest is null
                ? "测速完成，但没有 API 成功返回。"
                : $"测速完成，共 {results.Count} 个 API；最快：{fastest.ProviderName} / {fastest.Name}（{fastest.AverageLatencyMs:0} ms）。";
        }
        catch (Exception ex)
        {
            ApiManagementStatus = ex.Message;
        }
        finally
        {
            IsTestingApis = false;
        }
    }

    private void UseSelectedProvider_Click(object? sender, RoutedEventArgs e)
    {
        var profile = SelectedApiProfile;
        if (profile is null)
            return;
        Settings.ActiveProvider = profile.ProviderKind;
        RefreshVisibleProfiles();
        RaiseProviderProperties();
        OnPropertyChanged(nameof(CanUseSelectedProvider));
        ApiManagementStatus = $"已手动切换到提供商「{profile.ProviderName}」，不会自动切回。";
        _ = _weatherService.RefreshAsync();
    }

    private async void SearchButton_Click(object? sender, RoutedEventArgs e) =>
        await SearchCityAsync();

    private void ReadClassIslandCity_Click(object? sender, RoutedEventArgs e)
    {
        try
        {
            var serviceType = Type.GetType("ClassIsland.Services.SettingsService, ClassIsland");
            var service = serviceType is null ? null : IAppHost.Host?.Services.GetService(serviceType);
            var settings = serviceType?.GetProperty("Settings")?.GetValue(service);
            if (settings is null)
            {
                SearchStatus = "无法读取 ClassIsland 天气设置。";
                return;
            }

            var city = settings.GetType().GetProperty("CityName")?.GetValue(settings) as string;
            if (string.IsNullOrWhiteSpace(city))
            {
                SearchStatus = "ClassIsland 当前没有设置天气城市。";
                return;
            }

            var latitude = ReadDoubleProperty(settings, "WeatherLatitude");
            var longitude = ReadDoubleProperty(settings, "WeatherLongitude");
            var cityKeyword = city.Split('(', 2)[0].Trim();
            Settings.CityName = cityKeyword;
            SearchKeyword = cityKeyword;

            if (latitude is >= -90 and <= 90 && longitude is >= -180 and <= 180 &&
                Math.Abs(latitude.Value) > 0.000001 && Math.Abs(longitude.Value) > 0.000001)
            {
                Settings.Latitude = latitude.Value.ToString("0.####", CultureInfo.InvariantCulture);
                Settings.Longitude = longitude.Value.ToString("0.####", CultureInfo.InvariantCulture);
                SearchStatus = $"已读取 ClassIsland 城市「{cityKeyword}」及坐标。";
                _ = _weatherService.RefreshAsync();
            }
            else
            {
                SearchStatus = $"已读取 ClassIsland 城市「{cityKeyword}」，正在通过当前提供商搜索坐标…";
                _ = SearchCityAsync();
            }
        }
        catch (Exception ex)
        {
            SearchStatus = $"读取 ClassIsland 城市失败：{ex.Message}";
        }
    }

    private static double? ReadDoubleProperty(object target, string propertyName)
    {
        var value = target.GetType().GetProperty(propertyName)?.GetValue(target);
        return value is null ? null : Convert.ToDouble(value, CultureInfo.InvariantCulture);
    }

    private async Task SearchCityAsync()
    {
        if (string.IsNullOrWhiteSpace(SearchKeyword))
        {
            SearchStatus = "请输入要搜索的城市名称或经纬度。";
            return;
        }

        var profile = SelectedApiProfile is { IsEnabled: true } selected &&
                      selected.ProviderKind == Settings.ActiveProvider &&
                      (selected.ProviderKind != WeatherProviderKind.QWeather ||
                       !string.IsNullOrWhiteSpace(selected.ApiHost))
            ? selected
            : _weatherService.GetPreferredProfile();
        if (profile is null)
        {
            SearchStatus = "请先在 API 管理中添加并启用一个 API。";
            return;
        }

        if (!WeatherProviderCatalog.Get(Settings.ActiveProvider).SupportsCitySearch)
        {
            SearchStatus = "当前提供商不支持城市搜索，请手动填写经纬度。";
            return;
        }

        SearchStatus = "搜索中…";
        try
        {
            var result = await _client.LookupCityAsync(profile, SearchKeyword);
            SearchResults.Clear();
            foreach (var city in result.Location ?? new List<CityLocation>())
                SearchResults.Add(city);
            OnPropertyChanged(nameof(HasSearchResults));
            OnPropertyChanged(nameof(HasSearchFeedback));
            SearchStatus = SearchResults.Count == 0
                ? "未找到匹配的城市。"
                : $"找到 {SearchResults.Count} 个结果，点击选择后才会改变当前城市和坐标。";
        }
        catch (Exception ex)
        {
            SearchStatus = $"搜索失败：{ex.Message}";
        }
    }

    private async void SearchResults_SelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (e.AddedItems.Count == 0 || e.AddedItems[0] is not CityLocation city)
            return;

        Settings.CityName = city.Name ?? Settings.CityName;
        Settings.Latitude = city.Lat ?? Settings.Latitude;
        Settings.Longitude = city.Lon ?? Settings.Longitude;
        SearchKeyword = city.Name ?? SearchKeyword;
        SearchStatus = $"已选择 {city.DisplayName}（{city.Lat}, {city.Lon}）。";
        await _weatherService.RefreshAsync();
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
