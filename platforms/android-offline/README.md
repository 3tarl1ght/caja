# Caja Android 离线版

使用 Kotlin 和 Jetpack Compose 开发，支持 Android 12 及以上。应用包名为 `app.caja.mobile.offline`。资料保存在应用私有目录，清除应用数据或卸载应用会删除资料。

## 使用

（1）工作台显示今日待办、今日完成、已逾期和今日专注。点击卡片可查看对应明细。

（2）通过「更多」进入日历计划、倒计时、专注计划、文本收藏、临时中转和外观设置。可自定义底栏前三个入口。

（3）在「周报记录」中按日期编辑日报，按周查看汇总。

（4）日历支持三日、单日、月历和列表。点击空白时段可新建待办或安排已有待办，默认时长 30 分钟。只有日期的待办显示在全天区。

（5）在「倒计时」中添加名称、目标日期和时间。到期后可编辑或删除。

## 构建

在 Android Studio 中打开本目录。使用 JDK 17 和 Android SDK Platform 37.1。Windows 下建议将工程放在纯英文路径，配置好 Android SDK 后执行以下命令。

```powershell
.\gradlew.bat :app:assembleDebug
.\gradlew.bat :app:assembleRelease
```

调试包位于 `app/build/outputs/apk/debug/`。发布包位于 `app/build/outputs/apk/release/`，需另行签名。项目不包含签名密钥。

## 第三方组件

（1）底栏和动效基于 [AndroidLiquidGlass](https://github.com/Kyant0/AndroidLiquidGlass) 适配，采用 Apache 2.0 许可。应用还使用 Backdrop 和 [Shapes](https://github.com/Kyant0/Shapes)。

（2）[COUI-Kit 17.0.1](https://github.com/ItosEO/COUI-Kit/tree/v17.0.1) 及图标通过 Maven 引入，采用 MPL 2.0 许可。

许可原文和第三方声明位于 [assets/licenses](app/src/main/assets/licenses)，随 APK 分发。
