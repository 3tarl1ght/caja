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

### 桌面待办与番茄钟

小号番茄钟显示倒计时，中号还能看到当前任务。你可以把重要事项单独放在桌面上，也可以把组件拖到屏幕边缘，暂时收起一半。

[![桌面贴纸模式下的待办清单、重要事项和两种尺寸的番茄钟](docs/previews/widgets.png)](docs/previews/widgets.png)

### 从待办到专注计划

记下待办时不用填日期。准备开始时，把任务拖入专注计划，按分钟或比例分配时间。短休计入总时长，午休等时段可以单独跳过。

[![待办事项按分类筛选，用星标标出重要事项](docs/previews/tasks.png)](docs/previews/tasks.png)

### 从每日记录到周报

日报会汇入当天完成的事项和专注时长。周末勾选要汇总的日期，可以手写周报，也可以用自己配置的模型整理草稿。归档后还能按月、按年汇总。

[![勾选每日记录整理周报，查看已归档的历史版本](docs/previews/weekly.png)](docs/previews/weekly.png)

### 文本收藏

按分类保存常用模板、读书笔记和评审清单。

[![文本收藏中的笔记、清单和常用模板](docs/previews/favorites.png)](docs/previews/favorites.png)

### 临时中转

临时存放文字和图片，设置自动清除时间。想长期保留的文字可以直接转为收藏。

[![临时中转的文字、图片和清除时间](docs/previews/transfer.png)](docs/previews/transfer.png)

### 深色模式

[![深色工作台上的七天完成情况与专注计划](docs/previews/activity.png)](docs/previews/activity.png)

以上为 Windows 版演示数据。桌面贴纸使用示例壁纸，点击图片可查看原图。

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
