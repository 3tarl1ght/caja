<div align="center">
  <img src="images/caja.png" width="84" alt="Caja">
  <h1>Caja</h1>
  <p>把待办排进日历，留出专注时间，用每天的完成记录整理周报。</p>
  <p><a href="https://github.com/3tarl1ght/caja/releases/latest">下载最新版</a>　<a href="https://github.com/3tarl1ght/caja/releases">版本记录</a>　<a href="https://github.com/3tarl1ght/caja/issues">反馈问题</a>　<a href="#移动端多比例适配">移动端多比例适配</a></p>
</div>

## 下载与安装

在 [最新 Release 的 Assets](https://github.com/3tarl1ght/caja/releases/latest) 中按设备下载。每个版本提供独立的安装文件和 SHA256SUMS.txt 校验清单。

| 系统 | 安装方式 |
| --- | --- |
| Windows 11 x64 | 升级前请备份资料，从系统托盘退出旧版。将 Windows ZIP 完整解压到新文件夹，运行 `Caja Desktop.exe`。 |
| Android 12 及以上 | 下载 Android APK，直接安装或覆盖升级。卸载或清除应用数据会删除本机资料。 |

## AI 拆分待办

Windows 工作台和 Android 新建待办页都能打开「AI 拆分」。例如输入「明早九点开会，下午整理纪要，周五前提交预算」，检查拆分结果，勾选要添加的事项并确认。

首次使用请在 Windows「设置 → AI 模型」或 Android「更多 → 模型设置」配置模型。点击发送后，客户端会将输入的文字和本机时间发给所选模型。手动添加待办可离线使用。

## 离线使用与个人云空间

Windows 和 Android 各提供一个安装文件。打开即可免费离线使用，不要求注册。旧版的本机资料保留在离线空间。

（1）需要多设备同步时，在 Windows「设置」或 Android「更多」打开「个人云空间」。首次使用选择「邀请码注册」。已有账号可直接登录。

（2）云空间当前优惠价为 **9.9 元 / 365 天**。请先发邮件到 [843684999@qq.com](mailto:843684999@qq.com?subject=Caja) 咨询付款方式。人工核款后通过邮件发放一次性邀请码。续期时在原账号兑换新码，有效期从原到期时间和当前时间中较晚者起算。到期后仍可读取云端已有资料，续期后恢复上传。

（3）登录后使用独立的账号空间。首次登录不会上传离线资料。如需合并，请选择「导入离线资料」并确认。仅补充云端没有的记录，已有的同一记录、同日正文和已删除记录会跳过。原离线资料保留。

（4）待办、分类、日历排期、倒计时、日报正文和文本收藏可跨端同步。Windows 的专注计划、工作记录和归档报告、Android 的专注统计各自在同平台同步。临时中转、模型密钥和外观设置留在本机。

（5）账号资料通过 HTTPS 传输，保存在阿里云服务器和设备缓存中，未采用端到端加密。退出后回到离线空间，账号缓存仍保留在设备上。换设备前建议点「立即同步」并核对状态。请勿将密码、邀请码、付款凭证或私人资料发到公开 Issue。

## Android

左右滑动可切换标签页。按住按钮再拖动，可看到形变和跟随手指的光效。导航旁的加号默认使用金黄色，可在「更多 → 外观」选择预设颜色或输入六位十六进制色值。

工作台展示今天的待办和近 7 天的专注趋势。在「更多」里打开日历计划和倒计时，也可以像下图这样，把两个常用功能固定到底栏。

<p align="center">
  <img src="images/android-home.png" width="31%" alt="Android 工作台的今日待办与近 7 天专注趋势">
  <img src="images/android-calendar.png" width="31%" alt="Android 日历的三日时间轴与全天事项">
  <img src="images/android-countdown.png" width="31%" alt="Android 深色模式下的倒计时和进度">
</p>

## Windows

Windows 工作台把专注趋势、当天的专注计划和待办放在一起。新建资料空间默认使用安卓液态玻璃和中性灰背景。在「设置 → 外观」中可切换 COUI 或其他背景，点击「调节材质」可实时预览并保存参数。升级会保留已保存的外观设置。

<p align="center">
  <img src="images/windows-home.png" width="96%" alt="Windows 浅色工作台的专注趋势、时间分配与待办">
</p>

从侧栏进入「日历计划」，把待安排事项拖到时间轴。周视图将全天事项放在上方，按时段排列其他任务。在日历里勾选完成，待办列表也会同步更新。「周报记录」可以按日整理工作内容，汇总专注时间。

<p align="center">
  <img src="images/windows-dark.png" width="96%" alt="Windows 深色模式下的日历周视图与全天事项">
</p>

## 反馈与使用范围

本仓库用于发布客户端、展示界面和接收反馈。

遇到问题请在 [Issues](https://github.com/3tarl1ght/caja/issues/new) 中写明系统、Caja 版本、复现步骤和预期结果。请先隐去截图中的个人资料。不要提交账号密码、令牌或本机数据库。

官方程序限个人非商业使用。许可及第三方声明随客户端提供。

## 移动端多比例适配

下图以 Android 为例，展示同一套功能在不同窗口比例下的布局。

**手机横屏**

把手机转到横屏，导航会移到屏幕短边。新建待办时，左侧写标题和备注，右侧设置分类、日期、时段和重要性。键盘弹出后，输入区会自动扩展，保存按钮仍在手边。

<p align="center">
  <img src="images/android-landscape.png" width="92%" alt="手机横屏新建待办，输入区和选项同时可见">
</p>

**折叠屏与平板**

接近方形的折叠内屏使用连续的整页布局。四项统计排成一行，今日待办和近七天专注时间依次往下看。点开待办后，整页用于编辑。

平板竖屏保留底部悬浮导航。宽屏横向窗口使用带文字的侧栏，工作台可以同时查看今日待办、日程和专注趋势。

<p align="center">
  <img src="images/android-square.png" width="36%" alt="接近方形的内屏工作台">
  <img src="images/android-tablet.png" width="59%" alt="平板横屏工作台与常用功能侧栏">
</p>

在「更多 → 外观 → 屏幕方向」选择跟随系统、锁定竖屏或锁定横屏。布局按窗口实际可用空间调整。横竖屏滚动时，经过顶部的内容逐渐模糊，标题和操作按钮保持清晰。
