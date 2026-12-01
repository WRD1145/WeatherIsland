using System.Collections.Specialized;
using System.ComponentModel;
using System.IO;
using System.Net;
using ClassIsland.Core.Abstractions;
using ClassIsland.Core.Attributes;
using ClassIsland.Core.Extensions.Registry;
using ClassIsland.Shared.Helpers;
using ClassIslandWeather.Models;
using ClassIslandWeather.Services;
using ClassIslandWeather.Views.Components;
using ClassIslandWeather.Views.SettingsPages;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace ClassIslandWeather;

[PluginEntrance]
public class Plugin : PluginBase
{
    private string _settingsPath = string.Empty;

    public PluginSettings Settings { get; private set; } = new();

    public override void Initialize(HostBuilderContext context, IServiceCollection services)
    {
        _settingsPath = Path.Combine(PluginConfigFolder, "Settings.json");
        MigrateLegacySettings(_settingsPath);
        Settings = ConfigureFileHelper.LoadConfig<PluginSettings>(_settingsPath);
        Settings.ApiProfiles ??= new();
        Settings.PropertyChanged += (_, _) => SaveSettings();
        Settings.ApiProfiles.CollectionChanged += OnApiProfilesChanged;
        foreach (var profile in Settings.ApiProfiles)
            profile.PropertyChanged += OnApiProfileChanged;

        Settings.EnsureApiProfiles();
        SaveSettings();

        services.AddSingleton(Settings);
        services.AddSingleton<JwtTokenProvider>();
        services.AddSingleton(_ => new HttpClient(new HttpClientHandler
        {
            AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate
        })
        {
            Timeout = TimeSpan.FromSeconds(20)
        });
        services.AddSingleton<QWeatherClient>();
        services.AddSingleton<WeatherProviderClient>();
        services.AddSingleton<ApiReachabilityTester>();
        services.AddSingleton<SpeedTestThrottle>();

        // WeatherService 在首个组件创建时由 DI 实例化并开始定时刷新。
        services.AddSingleton<WeatherService>();

        services.AddSettingsPage<QWeatherSettingsPage>();
        services.AddComponent<WeatherComponent, WeatherComponentSettingsControl>();
    }

    private static void MigrateLegacySettings(string newSettingsPath)
    {
        // 从旧插件 ID classisland.weather.qweather 迁移配置，避免改 ID 后丢失凭据和城市。
        var newDirectory = Path.GetDirectoryName(newSettingsPath);
        var pluginsDirectory = newDirectory is null ? null : Path.GetDirectoryName(newDirectory);
        if (newDirectory is null || pluginsDirectory is null || File.Exists(newSettingsPath))
            return;

        var legacySettingsPath = Path.Combine(
            pluginsDirectory, "classisland.weather.qweather", "Settings.json");
        if (!File.Exists(legacySettingsPath))
            return;

        Directory.CreateDirectory(newDirectory);
        File.Copy(legacySettingsPath, newSettingsPath);
    }

    private void SaveSettings() =>
        ConfigureFileHelper.SaveConfig(_settingsPath, Settings);

    private void OnApiProfilesChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (e.OldItems is not null)
        {
            foreach (WeatherApiProfile profile in e.OldItems)
                profile.PropertyChanged -= OnApiProfileChanged;
        }

        if (e.NewItems is not null)
        {
            foreach (WeatherApiProfile profile in e.NewItems)
                profile.PropertyChanged += OnApiProfileChanged;
        }

        SaveSettings();
    }

    private void OnApiProfileChanged(object? sender, PropertyChangedEventArgs e)
    {
        // 延迟统计会在每次刷新后变化，不必立即写盘；用户可编辑的字段才需要持久化。
        if (e.PropertyName == nameof(WeatherApiProfile.AverageLatencyMs))
            return;
        SaveSettings();
    }
}
