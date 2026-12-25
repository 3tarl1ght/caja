<div align="center">
  <img src="images/caja.png" width="84" alt="Caja">
  <h1>Caja</h1>
  <p>用 AI 整理待办，把任务排进日历，在电脑和手机上接着做。</p>
  <p><a href="https://github.com/3tarl1ght/caja/releases/latest">下载最新版</a>　<a href="https://gitee.com/xushengqing1/caja">Gitee 镜像</a>　<a href="#ai-功能">AI 功能</a>　<a href="#多设备同步">多设备同步</a>　<a href="#移动端全比例适配">移动端全比例适配</a>　<a href="https://github.com/3tarl1ght/caja/issues">反馈问题</a></p>
</div>

## 下载与安装

Caja 客户端需要注册并登录账号。[查看 0.8.9 更新](https://github.com/3tarl1ght/caja/releases/tag/v0.8.9)　[下载校验清单](https://github.com/3tarl1ght/caja/releases/download/v0.8.9/SHA256SUMS.txt)

| 下载 Caja | 安装与升级 |
| --- | --- |
| [Windows 11 x64（0.8.7 ZIP）](https://github.com/3tarl1ght/caja/releases/download/v0.8.9/Caja-0.8.7-windows-x64.zip) | 备份资料，从托盘退出旧版。完整解压到新文件夹，运行 `Caja Desktop.exe`。首次使用请注册并登录。 |
| [Android 12 及以上（0.8.9 APK）](https://github.com/3tarl1ght/caja/releases/download/v0.8.9/Caja-0.8.9-android.apk) | 直接安装或覆盖升级。首次使用请注册并登录。卸载或清除应用数据会删除本机资料。 |
| [Web 本机预览版（0.8.7 ZIP）](https://github.com/3tarl1ght/caja/releases/download/v0.8.9/Caja-0.8.7-web-preview.zip) | 安装 Node.js 22.13 或更新版本。解压后运行 `node server.mjs --open`，Windows 也可双击 `start.cmd`，随后注册并登录。 |

**升级前先备份。** Android 直接覆盖安装。Windows 请先从托盘完全退出，再将完整 ZIP 解压到新文件夹。使用重复和提醒前，请将同一账号的设备都升级到 0.6.0 或更高版本，避免旧版编辑并同步时清除新规则。0.5.5 和 0.5.6 用户请手动下载安装一次。

Web 预览版在本机运行，资料按浏览器和站点分别保存。清除站点数据前请先导出备份。关闭网页后无法保证即时提醒。

## [Caja 0.8.9 更新](https://github.com/3tarl1ght/caja/releases/tag/v0.8.9)

（1）修复液态玻璃参数页未选中预设时分段按钮发白不透明的问题，并恢复顶部分段文字在明暗反差较大壁纸上的对比度。

（2）材质参数调节滚动区新增上下边缘渐进模糊与羽化渐变，消除内容滚出边界时的生硬截断。

（3）移除壁纸顶部左右灰白色块，按窗口可见顶部壁纸独立匹配系统状态栏图标与页面顶栏前景，解决深色顶壁纸下标题与图标对比度不足的问题。

（4）本次仅发布 Android 0.8.9。Windows 安装包与 Web 本机预览版暂不提供新版本，沿用已验证的 0.8.7 安装包，更新清单按平台分别校验。

## [Caja 0.8.8 更新](https://github.com/3tarl1ght/caja/releases/tag/v0.8.8)

（1）Android 全页面顶部滚动改用连续渐进式模糊，长页面底部内容自然延续至悬浮底栏下方。移除左上角标题玻璃边框并修复工作台双行标题裁切。

（2）替换原有内置壁纸，新增 34 张按竖屏（12 张）、方屏（10 张）与横屏（12 张）比例分类的多风格内置壁纸，外观页按当前屏幕比例自动匹配对应壁纸库。

（3）本次仅发布 Android 0.8.8。Windows 安装包与 Web 本机预览版暂不提供新版本，沿用已验证的 0.8.7 安装包，更新清单按平台分别校验。

## [Caja 0.8.7 更新](https://github.com/3tarl1ght/caja/releases/tag/v0.8.7)

（1）新账号注册后赠送 7 天 PRO 体验。我的会员页面分别展示 PLUS 与 PRO 权益，使用统一口令兑换，服务器判断口令对应的会员类型。

（2）会员卡支持浅色与深色半透明材质，未登录时不再显示会员等级。会员到期后资料保留为只读，可以导出或重新开通。

（3）系统更新保留独立页面，点击立即更新后在当前页面展示动画、进度和校验状态。AI 录入改为输入框内的灰色示例提示。

（4）登录页、个人设置回退和会员入口在 Android、Windows、Web、鸿蒙与 Apple 端统一。已有打卡项页面保持原有列表，仅优化无打卡项状态。

（5）云端 AI 仅在有效 PRO 会员期间可启用，普通账号无法绕过会员等级。

## [Caja 0.8.2 更新](https://github.com/3tarl1ght/caja/releases/tag/v0.8.2)

（1）启动后自动检查更新，发现新版时显示版本提示，下载与安装仍需用户明确确认。

（2）更多页面保留新增按钮，底部 Dock 与页面内容保持一致。

（3）账号卡片、日历计划、农历开关和重要日期入口继续沿用 0.8.1 的完整改动。

## [Caja 0.8.1 更新](https://github.com/3tarl1ght/caja/releases/tag/v0.8.1)

（1）账号卡片显示 PLUS 与 PRO 会员状态，普通云服务和 AI 会员关系更清晰。

（2）日历计划支持月历样式，重要日期可直接创建，农历显示可以按需开关。

（3）Android 更多页重新分组，Windows 和 Web 日历工具区支持农历切换。

（4）Web 预览包已更新到 0.8.1。Windows 安装包沿用已验证的 0.8.0 包，检测更新仍按平台清单分别校验。

## [Caja 0.7.2 更新](https://github.com/3tarl1ght/caja/releases/tag/v0.7.2)

（1）**统一壁纸上的文字颜色。** 设置照片后，Caja 根据整张图片的明暗选择文字颜色。工作台、待办、日历、报告和设置保持正文颜色一致。Android 的「边缘暗化」默认关闭，可在「个人设置」的「外观」中开启。

（2）**打开专注计划就能开始。** 可以先选时长直接计时。手机上点「加入待办」，进入全屏页面搜索、多选，确认后按选择顺序加入。Windows 可在同一窗口安排任务和时间。

（3）**改善玻璃控件的显示。** 修复 Android 待办分类边缘的灰条、长列表文字透过底栏、输入日报时壁纸跳动等问题。桌面小组件可单独设置高光、光泽、边缘厚度与色散。

（4）**更新 Windows 与 Web 本机预览版。** Windows 侧栏、卡片、工具栏和菜单统一使用外观设置中的材质，修复多层菜单的点击问题。Web 同步调整了壁纸、底栏、日期选择与专注操作。

<p align="center">
  <img src="images/android-focus-start.png" width="31%" alt="选择时长后直接开始专注">
  <img src="images/android-focus-choose.png" width="31%" alt="查找并多选待办">
  <img src="images/android-focus-timer.png" width="31%" alt="开始计时后查看当前待办与剩余时间">
</p>

选好 25 分钟就能直接开始。也可以像图中这样加入两项待办，Caja 自动分成 13 分钟和 12 分钟两段。截图来自运行正式版的 Android 模拟器，使用示例数据。

<p align="center">
  <img src="images/android-home-light.png" width="48%" alt="Android 桌面小组件，浅色方卡">
  <img src="images/android-home-dark.png" width="48%" alt="Android 桌面小组件，深色方卡">
</p>

Android 桌面小组件的浅色、深色方卡。使用模拟器渲染和示例数据，点图可查看大图。

共享分类和新版云端日程解析依赖配套服务，本次客户端发布暂未开放这两项云端能力。重复和提醒在登录后的本机工作区中可用。

<p align="center">
  <img src="images/android-edit.png" width="31%" alt="长按工作台卡片后拖动手柄调整尺寸">
  <img src="images/android-widgets.png" width="31%" alt="添加日历组件时预览四种尺寸">
  <img src="images/android-ai.png" width="31%" alt="待办页的 AI 录入与 AI 分类菜单">
</p>

Android 和 Windows 在「检测更新」里从 Gitee 下载安装包，Windows 客户端会自动合并分卷。手动安装可直接下载 GitHub 完整 ZIP。

## AI 功能

**一次写下几件事，按你平时的习惯归类。** 打开「AI 录入」，把明天的安排写在一起。Caja 会逐条提取待办和时间，参考你过去把相似事项放在哪一层，给出分类建议。

![AI 录入示意图。部门例会放进工作，退款接口回归放进工作下的商城，买牛奶和鸡蛋放进生活下的采购，送样品留待确认。](images/caja-ai.png)

同样是「回归商城退款接口」，如果你一直把这类任务记在「工作」，Caja 会优先建议「工作」。如果你习惯按项目细分，它可以建议「工作 / 商城」。**同一批待办里，一级、二级分类可以混用。** 确认前可以改时间、换分类，或取消勾选某一项。

（1）**整理已有待办。** 在「待办 → AI 操作 → AI 分类」选择全部未完成或仅未分类的事项，每批最多 60 条。已有分类的调整和拿不准的建议默认不勾选。核对后，一键应用所选建议。

（2）**决定待定事项的去向。** 可以一起放进「其他」。已有就复用，没有则在确认时创建。也可以当场新建分类并把待办放进去。

（3）**从日报到年终总结。** 五种报告都能手写，点「AI 整理」只处理当前正文。周报、月报、季度总结和年终总结还可从已有记录生成。选「按日期拼接」在本机保留原文。选「AI 汇总」先按日期勾选来源，确认后由 AI 按项目归纳进展。五种报告均可导出 TXT、CSV 和 PDF，Android 导出后可直接分享。

**云端 AI 需要 PRO 会员权益。** 登录 Caja 后，任务一经云端接收，就可以切换页面或收起应用。Windows 在托盘运行时会提醒，Android 支持系统通知。请在 24 小时内回到提交任务的设备，用原账号核对并保存结果。

<details>
<summary>如何开启 AI、自选模型，哪些资料会发给模型？</summary>

（1）在 Windows「AI 入口 → AI 设置」或 Android「更多 → AI 入口 → AI 设置」选择服务。两种方式都需先勾选 AI 数据安全条款。PRO 会员与 PLUS 会员分开，具体开通方式以「我的会员」页面为准。

（2）使用自定义 API 时，本机直接请求你选择的服务商，费用由服务商决定。处理期间需要保持应用在前台并留在当前页面。切换到云端 AI 后，Windows 完全退出也可在下次启动时取回有效期内的结果。Android 可在「更多 → AI 入口 → AI 任务」查看，后台调度和通知权限可能影响提醒时间。

（3）AI 录入发送输入文字和本机日历信息，归类习惯在本机匹配。AI 分类每次向模型发送最多 12 条待办的标题、当前分类编号和候选分类路径，不发送备注。整理报告会发送所选资料和相关日期。

（4）云端 AI 由 Caja 服务器将请求转给模型服务。主动提交给 AI 的内容不在下方云同步的端到端加密范围内。

</details>

## 多设备同步

**电脑排好今天的任务，手机上勾掉已完成的事。** 在 Windows 和 Android 登录同一个 Caja 账号，完成个人云空间设置。同步后，回到电脑就能看到例会已完成，接口回归和购物仍待处理。

![多设备同步示意图。Windows 和 Android 的今日待办中，部门例会均已完成，接口回归和购物仍待处理。](images/caja-sync.png)

| 同步范围 | 包含内容 |
| --- | --- |
| Windows 与 Android 互通 | 待办及完成状态、分类、日历排期、重要日期、日报正文、周报、月报、季度总结、年终总结及来源快照、文本收藏 |
| 同平台设备之间 | Windows 的专注计划、工作记录和日报归档版本。Android 的专注统计 |
| 留在本机 | 临时中转、外观设置、自定义 API 密钥、待复核 AI 任务的本机记录 |

**首次同步前，请先将所有设备更新到 0.6.0 或更高版本。** 首次设置默认选中端到端加密，保存恢复密钥并确认后生效。新设备使用恢复密钥解锁。选择稍后设置会暂停同步。换设备前建议点「立即同步」并核对状态。

到期后云端资料保留为只读，不会自动删除。可以导出资料或重新开通会员。本机资料与云端资料分开保存，导入前会展示差异并要求确认。

<details>
<summary>查看注册、续期、资料导入与恢复密钥说明</summary>

（1）可在启动页登录，或从 Windows「设置」、Android「更多 → 个人设置」进入「我的会员」。新账号注册后赠送 7 天 PRO 体验。登录后可在会员页查看权益并使用统一兑换口令。

（2）账号可填写 QQ 号的数字部分，无需带 `@qq.com`。请为 Caja 单独设置密码。新密码长度为 6 至 128 位，字母、数字、符号至少包含两类。旧密码仍能登录。登录凭据最长有效 6 个月，修改密码后其他设备需重新登录。

（3）口令类型由服务器判断，可兑换 PLUS 或 PRO。会员到期后仍可读取已有云端资料并导出，续期后恢复写入。登录期限与会员期限分别计算。

（4）本机资料与账号空间相互独立。导入时只补充云端缺少的记录，跳过已有的同一记录、同日正文和已删除记录。账号资料通过 HTTPS 传输，保存在阿里云服务器和设备缓存中。退出登录会清除本机凭据，账号缓存仍保留在设备上。

（5）可在已解锁设备的我的会员中查看恢复密钥。请另行妥善保存。服务器无法替你找回密钥。请勿把恢复密钥、密码、兑换口令、付款凭证或私人资料发到公开 Issue。

</details>

## 报告记录

（1）**汇总前核对来源。** 点「AI 汇总」查看来源日期和已选篇数，展开原文，取消勾选不需要的记录。确认后只发送选中的内容。

（2）**手写后整理正文。** 日报、周报、月报、季度总结和年终总结都能直接写。点「AI 整理」只处理当前正文。需要保留原文时，选「按日期拼接」在本机按时间排列，无需调用 AI。

（3）**统一选择器样式。** Android 的报告类型与周期按钮共用字号和字重。Windows 下拉菜单和两端周期选择器使用中性选中材质，适配液态玻璃与 COUI 的深浅色外观。

点「今天」按日历圆点找回日报。点「本周」查看周次、起止日期和保存状态。跨月周按周日归属。可在「功能管理」中隐藏季度总结，已有报告保留，年终总结仍可直接汇总月报。

<p align="center">
  <img src="images/android-report-types.png" width="30%" alt="通过 COUI 菜单选择报告类型">
  <img src="images/android-weekly.png" width="30%" alt="周报来源、按日期拼接与版本切换">
  <img src="images/android-report.png" width="30%" alt="日报正文、导出与保存">
</p>
<p align="center">
  <img src="images/android-report-days.png" width="30%" alt="圆点标记已有日报的日期">
  <img src="images/android-report-weeks.png" width="30%" alt="按月查看周次和已保存的周报">
  <img src="images/android-report-quarter.png" width="30%" alt="深色 COUI 季度选择器">
</p>

## Android

左右滑动可切换标签页。按住按钮再拖动，可看到形变和跟随手指的光效。导航旁的加号默认使用金黄色，可在「更多 → 个人设置 → 外观」选择预设颜色或输入六位十六进制色值。

工作台可以同时显示当日安排、重要日期和专注趋势。在「更多 → 个人设置 → 功能管理」自定义底栏，常用页面可以直接放到手边。

<p align="center">
  <img src="images/android-home.png" width="31%" alt="Android 工作台的当日安排、重要日期与专注趋势">
  <img src="images/android-calendar.png" width="31%" alt="Android 日历计划与全天事项">
  <img src="images/android-countdown.png" width="31%" alt="Android 重要日期与进度">
</p>

## Windows

从旧版升级时，请先备份并从托盘完全退出旧客户端。新版沿用原有资料目录，解压后直接打开 `Caja Desktop.exe` 即可。请勿将两个版本解压到同一个目录。

应用内工作台与桌面组件可以分别管理。工作台能添加日历、清单、统计和专注组件，桌面贴纸和置顶窗可单独调整位置与尺寸。在「设置 → 外观」切换材质、背景，升级会保留已保存的外观设置。

<p align="center">
  <img src="images/windows-home.png" width="96%" alt="Windows 工作台与常用组件">
</p>

<p align="center">
  <img src="images/windows-widgets.png" width="96%" alt="Windows 工作台的添加组件窗口">
</p>

从侧栏进入「日历计划」，把待安排事项拖到时间轴。周视图将全天事项放在上方，按时段排列其他任务。在日历里勾选完成，待办列表也会同步更新。「报告记录」可以按日整理工作内容，汇总专注时间。

<p align="center">
  <img src="images/windows-dark.png" width="96%" alt="Windows 深色模式下的日历周视图与全天事项">
</p>

## 反馈与使用范围

本仓库用于发布客户端、展示界面和接收反馈。Android 配图来自模拟器，Windows 配图来自本机客户端。页面内容为示例数据。

遇到问题请在 [Issues](https://github.com/3tarl1ght/caja/issues/new) 中写明系统、Caja 版本、复现步骤和预期结果。请先隐去截图中的个人资料。不要提交账号密码、令牌或本机数据库。

官方程序限个人非商业使用。许可及第三方声明随客户端提供。

## 移动端全比例适配

从手机竖屏到横屏，再到折叠屏内屏和平板，Caja 会根据窗口的可用空间调整导航和内容布局。点击配图可放大查看。

**手机横屏**

把手机转到横屏，导航会移到屏幕短边。新建待办时，可在顶部切换「手动填写」和「AI 录入」。手动填写时，左侧写标题和备注，右侧选分类、日期和时段，点右上角的星标即可标为重要。

<p align="center">
  <img src="images/android-landscape.png" width="92%" alt="手机横屏新建待办，输入区和选项同时可见">
</p>

**折叠屏与平板**

展开折叠屏后，工作台按可用宽度安排卡片。窄屏和宽屏可以分别保存布局。

平板竖屏保留底部悬浮导航。宽屏横向窗口使用带文字的侧栏，工作台可以同时查看今日待办、日程和专注趋势。

<p align="center">
  <img src="images/android-square.png" width="37%" alt="折叠屏展开后的近方形工作台">
  <img src="images/android-tablet.png" width="58%" alt="平板横屏工作台与常用功能侧栏">
</p>

在「更多 → 个人设置 → 外观 → 屏幕方向」选择跟随系统、锁定竖屏或锁定横屏。布局按窗口实际可用空间调整。横竖屏滚动时，经过顶部的内容逐渐模糊，操作按钮保持清晰。

## 特别鸣谢

特别感谢 [@TendernessGreed](https://github.com/TendernessGreed) 为 Caja 提供 UI 设计、动效和开发指导，参与测试并提出改进建议。
