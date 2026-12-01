# 开发环境配置

按[官方文档](https://docs.classisland.tech/dev/get-started/development-plugins.html)配置插件开发环境。

## Windows（官方推荐）

1. 安装 Windows 10 1803 及以上（x86_64）、[.NET 8.0 SDK](https://dotnet.microsoft.com/zh-cn/download/dotnet/8.0)、[Git](https://git-scm.com/)、[PowerShell Core](https://github.com/PowerShell/PowerShell)，以及 JetBrains Rider（建议）或 Visual Studio 2022（含 .NET 桌面开发工作负载）。
2. 克隆 ClassIsland 源码并初始化子模块：

   ```powershell
   git clone https://github.com/ClassIsland/ClassIsland.git
   cd ClassIsland
   git submodule update --init --recursive
   ```

3. 在 **PowerShell Core（`pwsh`）** 中执行（不要用系统自带的 `powershell.exe`）：

   ```powershell
   ./tools/plugin/build.ps1
   ```

   脚本会构建 ClassIsland Debug 版本，并设置 `ClassIsland_DebugBinaryFile` / `ClassIsland_DebugBinaryDirectory` 环境变量。执行后重启 IDE 以刷新环境变量。

4. 在本插件目录执行：

   ```powershell
   dotnet build
   dotnet build -p:CreateCipx=true   # 生成 cipx/ClassIslandWeather.cipx
   ```

## 本机（Linux）已完成的准备

- .NET SDK 目标版本：8.0.428 / 9.0.321 / 10.0.404（用 `dotnet --list-sdks` 确认实际安装状态）
- ClassIsland 源码的 `global.json` 要求 `9.0.100` 且 `rollForward=latestFeature`，所以 9.0.321 可满足插件本体构建脚本；8.0 用于插件目标框架，10.0 为已装版本
- 已安装 Git 与 PowerShell Core（`pwsh`）
- 已克隆 ClassIsland 源码到 `../ClassIsland`，并通过 HTTPS 重写初始化全部子模块
- 插件项目可独立 `dotnet restore && dotnet build`，并生成 cipx 插件包

> 注意：文档中的 `tools/plugin/build.ps1` 面向 Windows 桌面目标（`net8.0-windows10.0.19041.0`），在 Linux 上不能得到可运行的 ClassIsland 本体；插件本身是跨平台的 `net8.0`，可在 Linux 上构建打包。

## 调试插件

将 `cipx/ClassIslandWeather.cipx` 作为插件安装，或在 ClassIsland 的插件目录放入 `bin/Debug/net8.0/` 中的输出文件。启动 ClassIsland 后，在【应用设置】→【WeatherIsland】填写配置，再从【应用设置】→【组件】把「WeatherIsland 天气简报」拖到主界面。
