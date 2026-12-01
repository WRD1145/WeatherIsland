# WeatherIsland

适用于 **ClassIsland 2** 的多提供商天气插件。支持和风天气、高德、心知、OpenWeather、AccuWeather、Visual Crossing、Open-Meteo 与 WeatherAPI.com，可在主界面添加天气组件，显示实时天气、预报、预警、降水和空气质量。

> 插件 ID 已改为 `classisland.weather.weatherisland`，版本重新从 `1.0.0.0` 开始。首次启动会从旧 ID `classisland.weather.qweather` 的配置目录复制 `Settings.json`，保留原有 API 凭据和城市设置。
>
> 程序集名暂时保留 `ClassIslandWeather`，避免已加载组件的程序集标识变化；插件显示名统一切换为 **WeatherIsland**。

## 功能

- 实时天气：天气现象、温度、体感温度、湿度、风向风速、气压、能见度、紫外线指数等
- 每日预报：最高/最低温、白天与夜间天气现象、降水概率等（1–10 天）
- 城市搜索：在设置页按名称或坐标查询，自动填入经纬度
- 自动刷新：默认每 10 分钟更新一次，失败时保留上次数据并显示错误信息
- 认证方式：JWT（推荐）或 API KEY，两者互斥，切换设置会自动清空 Token 缓存

## 使用前准备

1. 在[和风天气开发者控制台](https://console.qweather.com/)创建项目和凭据，并记下控制台「设置」页面显示的 **API Host**。
2. 按身份认证方式准备凭据：
   - **JWT（推荐）**：生成 Ed25519 密钥对，将公钥上传到控制台凭据，记下凭据 ID（kid）、开发者 ID（iss）和项目 ID（sub）。可用 `openssl genpkey -algorithm ED25519 -out ed25519-private.pem` 生成私钥。
   - **API KEY**：直接在控制台创建 API KEY 凭据。

> 注意：和风天气正在逐步限制 API KEY 的每日请求量，建议优先使用 JWT。

## 插件配置

安装插件后，打开【应用设置】→【WeatherIsland】：

| 配置项 | 说明 |
| --- | --- |
| 天气提供商 | 可手动选择高德、心知、和风天气、OpenWeather、AccuWeather、Visual Crossing、Open-Meteo、WeatherAPI.com；切换后不会自动改变 |
| API 列表 | 按提供商分别添加多个 API 端点；同提供商内可设置优先级与延迟排序 |
| API Host | **和风天气必填**，与帐号一对一绑定；其他提供商使用固定官方地址 |
| 排序方式 | `手动优先级` 按优先级数字；`延迟优先` 在同一提供商内按实测延迟排序，失败时自动尝试下一个端点 |
| 测速全部 | 对所有提供商的所有已启用 API 执行一次带数据的测速并显示延迟；只更新测速结果，不会自动切换提供商 |
| 无认证测速 | 对各提供商根地址执行不带 API Key/JWT 的请求，检测 DNS、TLS、HTTP 可达性与延迟；所有测速共享 5 秒冷却，冷却从结果返回后开始 |
| 手动优先级 | 数字越小越优先；延迟优先时作为同分/未知延迟的兜底顺序 |
| 认证方式 | 和风天气支持 JWT 或 API KEY；其他提供商使用各自的 API KEY 字段 |
| API KEY | 选择 API KEY 认证时填写 |
| JWT 凭据 ID / 开发者 ID / 项目 ID | 选择 JWT 认证时填写，分别对应 kid / iss / sub |
| JWT 私钥 | 粘贴 PKCS#8 PEM 内容，或填写 `file:D:\path\to\ed25519-private.pem` 从文件读取 |
| JWT 有效期 | 默认 900 秒；插件会自动提前 60 秒重新签发 |
| 城市名称 | 当前天气位置对应的显示名称；由搜索并选择结果后写入，单纯搜索不会改变当前城市 |
| 读取 ClassIsland 城市 | 从 ClassIsland 内置天气设置读取当前城市；有坐标时直接同步，无坐标时自动使用当前提供商搜索 |
| 纬度 / 经度 | 天气查询坐标，最多两位小数；可用「搜索」按钮从 GeoAPI 获取 |
| 语言 | 和风天气多语言代码，默认 `zh` |
| 刷新间隔 | 自动刷新分钟数，默认 10 |
| 预报天数 | 1–10，默认 3 |
| 天气图标包 | 可选 `Lucide`、`Fluent Design`、`SF Symbols` 或 `纯文本`；复用 ClassIsland 内置天气图标模板 |
| 屏蔽预警关键词 | 一行一条，也支持逗号、分号分隔；匹配预警标题、描述、类型和发布单位 |
| 按预警档位屏蔽 | 可分别屏蔽蓝色、黄色、橙色、红色预警 |

配置会保存到插件配置目录（可在插件入口的 `PluginConfigFolder` 中查看）下的 `Settings.json`。私钥属于敏感信息，请妥善保管该文件。

不同提供商支持的数据不同，组件设置会按当前提供商隐藏不支持的项目：

| 提供商 | 实时 | 每日预报 | 预警 | 分钟级降水 | 空气质量 | 城市搜索 |
| --- | --- | --- | --- | --- | --- | --- |
| 高德天气 | ✓ | ✓ | — | — | — | ✓ |
| 心知天气 | ✓ | ✓ | — | — | — | — |
| 和风天气 | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ |
| OpenWeather | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ |
| AccuWeather | ✓ | ✓ | ✓ | — | — | — |
| Visual Crossing | ✓ | ✓ | ✓ | — | — | — |
| Open-Meteo | ✓ | ✓ | — | — | ✓ | ✓ |
| WeatherAPI.com | ✓ | ✓ | ✓ | — | ✓ | ✓ |

## 天气组件

在【应用设置】→【组件】中将「WeatherIsland 天气简报」组件添加到主界面。每个组件实例拥有独立设置：

| 组件设置 | 说明 |
| --- | --- |
| 显示天气信息 | 显示当前天气摘要；可切换「天气类型/气温」「仅天气类型」「仅气温」「完整信息（含体感/湿度/风速）」「空气质量 / AQI」；AQI 仅对支持的提供商显示 |
| 显示每日预报 | 显示未来两天的最高/最低温与天气现象 |
| 显示预警信号 | 显示正在生效的官方预警；需在和风天气控制台订阅预警服务 |
| 何时显示预警类型文字 | 始终显示 / 仅当没有对应图标时 / 从不显示；预警图标按和风天气 `icon` 代码显示对应图标 |
| 显示降水提示 | 显示降水开始或结束倒计时；需在和风天气控制台订阅分钟级降水服务 |
| 模糊长时间降雨倒计时时间显示精度 | 大于 60 分钟的倒计时以 0.5 小时为单位显示 |

要调整组件显示的城市，请到【应用设置】→【WeatherIsland】修改全局位置。若刷新失败，组件会保留上次数据并显示错误原因。组件底部会显示当前提供商要求的数据来源说明。

## 构建

插件面向 ClassIsland 2（.NET 8）。请先按[官方文档](https://docs.classisland.tech/dev/get-started/development-plugins.html)配置开发环境（含 GitHub Packages 的 NuGet 认证），然后在项目目录执行：

```bash
# 构建
dotnet build

# 同时生成可安装的 cipx 插件包（输出到 cipx/ 目录）
dotnet build -p:CreateCipx=true
```

打包时 SDK 会使用 `pwsh` 生成校验和文件。打包发布方式参见[插件发布文档](https://docs.classisland.tech/dev/plugins/publishing.html)。

## 数据来源与声明

天气数据来自[和风天气](https://www.qweather.com/)。请遵守其[使用限制](https://dev.qweather.com/docs/terms/restriction/)与[注明来源](https://dev.qweather.com/docs/terms/attribution/)要求。

预警图标使用 [QWeather Icons](https://icons.qweather.com/)，图标许可为 CC BY 4.0。


## 许可证

本项目使用 **GNU General Public License v3.0** 开源，完整条款见 [LICENSE](LICENSE)。

Copyright (C) 2026 WRD1145
