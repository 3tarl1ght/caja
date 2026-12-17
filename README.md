<div align="center">
  <img src="platforms/windows/Assets/Marks/Caja.png" width="88" alt="Caja">
  <h1>Caja</h1>
  <p>把待办排进今天的专注计划，让每天完成的事自然汇成周报。</p>
  <p><a href="https://github.com/3tarl1ght/caja/releases/latest">下载 Windows 版</a> · <a href="#界面预览">界面预览</a> · <a href="docs/guide.md">使用指南</a> · <a href="https://github.com/3tarl1ght/caja/issues">反馈问题</a></p>
</div>

![Caja 工作台，展示专注趋势、时间安排、待办事项和近期动态](docs/workbench.png)

## 开始使用

支持 **Windows 11 x64**。无需注册，数据保存在本机。安装包已包含运行时，日常使用不需要联网。

| 下载 | 使用方式 |
| --- | --- |
| [安装程序](https://github.com/3tarl1ght/caja/releases/download/v0.2.6/Caja-0.2.6-Setup-x64.exe) | 推荐。安装到当前用户目录，可创建桌面快捷方式 |
| [便携版](https://github.com/3tarl1ght/caja/releases/download/v0.2.6/Caja-0.2.6-windows-x64.zip) | 完整解压后运行 `Caja.exe`，请保留同目录的其他文件 |
| [校验清单](https://github.com/3tarl1ght/caja/releases/download/v0.2.6/SHA256SUMS.txt) | 在 PowerShell 中运行 `Get-FileHash .\Caja-0.2.6-Setup-x64.exe -Algorithm SHA256`，对照同名文件的校验值 |

0.2.6 暂未进行 Windows 代码签名，系统可能显示未知发布者。请从本项目的 Releases 下载。

**从旧版升级**　先保存还在编辑的内容，建议在设置中备份资料。直接运行 0.2.6 安装程序即可，无需在托盘中找 Caja。确认安装或卸载后，程序会请求当前安装目录中的 Caja 退出，等待 5 秒仍未退出时会强制关闭。其他目录的便携版不受影响。安装版和便携版共用当前用户的资料目录，卸载时保留本机资料。

## 界面预览

### 把待办和番茄钟放到桌面上

小号番茄钟只显示倒计时，中号还会显示正在做的事。待办组件可以单独列出重要事项。每个组件都能独立拖动、贴在桌面或靠边半隐藏。

[![深色渐变演示背景上的四个组件，包括待办清单、重要事项、小号倒计时和带任务名称的中号番茄钟](docs/previews/widgets.png)](docs/previews/widgets.png)

<details>
<summary>对比浅色和深色背景下的组件</summary>

| 浅色背景 · 统一黑字 | 深色背景 · 统一白字 |
| --- | --- |
| [![浅色背景上的待办和番茄钟](docs/previews/widgets-light.png)](docs/previews/widgets-light.png) | [![深色背景上的待办和番茄钟](docs/previews/widgets-dark.png)](docs/previews/widgets-dark.png) |

</details>

### 从待办到专注计划

记下任务时不用填日期。把两项待办拖进一段 120 分钟的计划，扣除 10 分钟短休，剩下的 110 分钟按 60% 和 40% 分配，分别是 66 分钟和 44 分钟。

| 待办事项 | 专注计划 |
| --- | --- |
| [![按分类筛选待办，用星标标出重要事项](docs/previews/tasks.png)](docs/previews/tasks.png) | [![用滑杆给两项任务分配 66 和 44 分钟](docs/previews/focus.png)](docs/previews/focus.png) |
| **安排时间** | **桌面组件库** |
| [![设置每次专注 30 分钟、休息 5 分钟，跳过中午 12 点到 1 点](docs/previews/schedule.png)](docs/previews/schedule.png) | [![添加待办和番茄钟实例，设置字色和玻璃效果](docs/previews/widget-library.png)](docs/previews/widget-library.png) |

### 从每日记录到周报

日报会汇入当天完成的事项和专注时长，你可以补上进展和明天的安排。周末勾选要汇总的日期，手写周报或用自己配置的模型整理草稿。归档后还能按月、按年继续汇总。

| 日报与当天工作 | 周报来源与历史版本 |
| --- | --- |
| [![日报编辑器、两件已完成的任务和归档记录](docs/previews/daily.png)](docs/previews/daily.png) | [![选择四天的记录整理周报，查看已归档的历史版本](docs/previews/weekly.png)](docs/previews/weekly.png) |

### 留下常用文字，暂存临时资料

把常用模板、读书笔记按分类收藏。临时文字和图片可以设置清除时间，想长期保留的文字也能直接转为收藏。

| 文本收藏 | 临时中转 |
| --- | --- |
| [![浏览收藏的阅读笔记、评审清单和复盘模板](docs/previews/favorites.png)](docs/previews/favorites.png) | [![查看临时文字、图片缩略图和自动清除时间](docs/previews/transfer.png)](docs/previews/transfer.png) |

### 深色模式

| 工作台 · 最近七天的完成情况 | 专注计划 · 任务与时间分配 |
| --- | --- |
| [![深色工作台的完成事项柱状图与专注计划环形图](docs/previews/activity.png)](docs/previews/activity.png) | [![深色模式下的专注时间轴与分配滑杆](docs/previews/focus-dark.png)](docs/previews/focus-dark.png) |

以上为 Windows 版演示数据，点击图片可看大图。桌面组件采用渐变背景展示。

## 数据与隐私

本版不提供跨设备同步。数据库位于 `%LOCALAPPDATA%\Caja\Offline`，正文未加密。可以在设置中创建和还原备份。[使用指南](docs/guide.md)说明了备份范围和临时内容的保留时间。

AI 功能默认不连接模型。配置兼容 Chat Completions 的本机或 HTTPS 接口后，仅当你主动生成并确认时，才向该接口发送选中的材料。密钥由当前 Windows 用户的 DPAPI 保护，不进入应用备份。反馈问题时请勿上传个人资料库、密钥或未经脱敏的工作记录。

## 从源码构建

在 Windows x64 上安装 PowerShell 7、.NET 10 SDK 与 Rust 工具链。已验证 .NET SDK 10.0.405 和 Rust 1.90.0 GNU。首次需要联网获取 NuGet 和 crates.io 依赖。

```powershell
rustup toolchain install 1.90.0-x86_64-pc-windows-gnu --profile minimal
$env:RUSTUP_TOOLCHAIN = '1.90.0-x86_64-pc-windows-gnu'
./build.ps1
```

脚本会执行 Rust 测试、原生接口检查和 .NET 集成测试，并将可运行程序放在仓库同级的 `artifacts/windows-x64`。已缓存依赖时可运行 `./build.ps1 -Offline`。Windows 界面测试使用隔离资料，请在交互式桌面依次运行。

```powershell
$exe = '../artifacts/windows-x64/Caja.exe'
./tests/Smoke-Windows.ps1 -Exe $exe
./tests/Navigation-Windows.ps1 -Exe $exe
./tests/Controls-Windows.ps1 -Exe $exe
```

[排程核心](https://github.com/3tarl1ght/caja/tree/v0.2.6/core) 使用 Rust 和 C ABI，`src` 包含计时、归档、存储与备份逻辑，`platforms/windows` 包含 WinUI 3 客户端和桌面组件。

## 使用范围

Caja 公开源码供非商业学习、研究和讨论。官方安装程序及便携版可供个人非商业日常使用。其他用途需另行授权。详见 [非商业使用许可](LICENSE.md) 与 [第三方声明](THIRD-PARTY.md)。
