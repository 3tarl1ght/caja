<div align="center">
  <img src="platforms/windows/Assets/Marks/Caja.png" width="88" alt="Caja">
  <h1>Caja</h1>
  <p>把待办排进今天的专注计划，让每天完成的事自然汇成周报。</p>
  <p><a href="https://github.com/3tarl1ght/caja/releases/latest">下载 Windows 版</a> · <a href="#界面预览">界面预览</a> · <a href="docs/guide.md">使用指南</a> · <a href="https://github.com/3tarl1ght/caja/issues">反馈问题</a></p>
</div>

## 开始使用

### Android 0.1.0

支持 **Android 12 及以上**。提供待办、专注计时、日报与周报、文本收藏和临时中转。资料保存在手机本地。可在「更多」的「外观」中切换 AndroidLiquidGlass 和 COUI-Kit。

[下载 Android APK](https://github.com/3tarl1ght/caja/releases/download/android-v0.1.0/Caja-0.1.0-android.apk)　[版本与校验清单](https://github.com/3tarl1ght/caja/releases/tag/android-v0.1.0)　[源码与构建说明](platforms/android-offline/README.md)

### Windows 0.2.10

支持 **Windows 11 x64**。无需注册，数据保存在本机。便携版已包含运行时，日常使用不需要联网。

| 下载 | 使用方式 |
| --- | --- |
| [便携版](https://github.com/3tarl1ght/caja/releases/download/v0.2.10/Caja-0.2.10-windows-x64.zip) | 完整解压后运行 `Caja.exe`，请保留同目录的其他文件 |
| [校验清单](https://github.com/3tarl1ght/caja/releases/download/v0.2.10/SHA256SUMS.txt) | 在 PowerShell 中运行 `Get-FileHash .\Caja-0.2.10-windows-x64.zip -Algorithm SHA256`，对照同名文件的校验值 |

0.2.10 暂未进行 Windows 代码签名，系统可能显示未知发布者。请从本项目的 Releases 下载。

**从旧版升级**　请先保存编辑并在设置中备份资料，退出旧版 Caja（包括托盘中的实例）。将 ZIP 完整解压到新文件夹后运行 Caja.exe。首次启动会尝试导入旧版资料，原目录中的文件会保留。

## 界面预览

### 桌面待办与番茄钟

待办和番茄钟都可以同时开启桌面贴纸与独立的置顶悬浮窗。拖到屏幕边缘即可半隐藏。

<p align="center">
  <a href="docs/previews/widgets-light.png">
    <img src="docs/previews/widgets-light.png" width="72%" alt="银灰色壁纸上并排放置的桌面待办清单和番茄钟">
  </a>
</p>

### Windows 界面

#### 浅色工作台

![Caja 浅色模式工作台，展示专注趋势、计划圆环与待办事项](docs/workbench.png)

#### 深色工作台

![Caja 深色模式工作台，展示专注趋势、计划圆环与待办事项](docs/previews/workbench-dark.png)

工作台截图使用演示数据，桌面贴纸截图使用示例壁纸。

## 从源码构建

在 Windows x64 上安装 PowerShell 7、.NET 10 SDK、Rust 工具链和 Visual Studio C++ 构建工具。已验证 .NET SDK 10.0.405 和 Rust 1.98.0 MSVC。首次需要联网获取 NuGet 和 crates.io 依赖。

```powershell
rustup toolchain install 1.98.0-x86_64-pc-windows-msvc --profile minimal
$env:RUSTUP_TOOLCHAIN = '1.98.0-x86_64-pc-windows-msvc'
./build.ps1
```

脚本会执行 Rust 测试、原生接口检查和 .NET 集成测试，并将可运行程序放在仓库同级的 `artifacts/windows-x64`。已缓存依赖时可运行 `./build.ps1 -Offline`。Windows 界面测试使用隔离资料，请在交互式桌面依次运行。

```powershell
$exe = '../artifacts/windows-x64/Caja.exe'
./tests/Smoke-Windows.ps1 -Exe $exe
./tests/Navigation-Windows.ps1 -Exe $exe
./tests/Controls-Windows.ps1 -Exe $exe
./tests/Corners-Windows.ps1 -Exe $exe
```

[排程核心](https://github.com/3tarl1ght/caja/tree/v0.2.10/core) 使用 Rust 和 C ABI，`src` 包含计时、归档、存储与备份逻辑，`platforms/windows` 包含 WinUI 3 客户端和桌面组件。

## 使用范围

Caja 公开源码供非商业学习、研究和讨论。官方安装程序及便携版可供个人非商业日常使用。其他用途需另行授权。详见 [非商业使用许可](LICENSE.md) 与 [第三方声明](THIRD-PARTY.md)。
