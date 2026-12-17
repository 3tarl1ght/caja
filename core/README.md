# Caja 排程核心

本目录是独立的 Cargo 工作区。Rust 领域层只接收计划参数，返回时间轴和任务分配。日期、时区、计时状态、提醒、账号与存储由调用端处理。编译同时产出可供 Rust 复用的 rlib 与供原生应用调用的 cdylib。

## 重建 Windows x64 DLL

需要 64 位 PowerShell 和 Windows x64 版 Rust。已验证 Rust 1.90.0、x86_64-pc-windows-gnu 及对应 rust-mingw，编译过程无需 Visual Studio。可使用已配置好 C++ 链接器的 MSVC 工具链。Cargo.lock 固定依赖版本，不需要私有包源。

使用已有 rustup 时，在此目录的 PowerShell 进程内选择工具链。

~~~powershell
rustup toolchain install 1.90.0-x86_64-pc-windows-gnu --profile minimal
$env:RUSTUP_TOOLCHAIN = '1.90.0-x86_64-pc-windows-gnu'
.\build-windows.ps1
~~~

请确保 cargo.exe 和 rustc.exe 均在当前进程的 PATH 中。

首次构建允许 Cargo 从公开仓库拉取依赖。已预热缓存后运行下列命令，全程只用本地资源。

~~~powershell
.\build-windows.ps1 -Offline
.\tests\verify-windows.ps1
~~~

构建脚本先运行测试，再编译 Release、复制 DLL 并在独立进程中验证 C ABI。固定输出为 **artifacts/win-x64/caja_core.dll**。应用只需复制此 DLL，无需复制 Rust 工具链。运行时若文件正被占用，请先退出使用该文件的测试程序。更改排程或 ABI 后需重新构建 DLL 和引用它的应用。

## ABI 1

函数声明见 [include/caja_core.h](include/caja_core.h)。采用 C 调用约定，入口无共享可变状态。调用方先验证 caja_abi_version() 等于 1。传给 caja_schedule 的输入是以 NUL 结尾的 UTF-8 JSON 对象，最长 1 MiB。输出指针指向只读 UTF-8 JSON。成功与错误两种结果均由调用方读取后交回 caja_free 一次。不得使用调用端的释放函数或缓存已释放的指针。caja_free(NULL) 安全。

~~~json
{
  "start": "11:30", "total": 120, "every": 30, "rest": 5,
  "blocks": [["12:00","13:00"]],
  "periods": [["09:00","11:30"],["13:30","17:00"]],
  "day": false, "weights": [60,40]
}
~~~

| 参数 | 规则 |
| --- | --- |
| start、total | 连续模式默认 11:30、120 分钟。总时长包含短休，遇到禁排区间顺延。可选 fixed=true 固定结束时间 |
| every、rest | 正整数分钟。连续模式默认 25 分钟，全天分段默认 30 分钟。短休默认 5 分钟，设为 0 关闭。尾段休息后至少保留 1 分钟工作 |
| blocks | 未传时默认跳过 12:00–13:00 和 18:00–19:00，传空数组关闭。每日重复，自动合并相邻及重叠区间，支持跨午夜。禁排时长可抵扣待休息时间 |
| day、periods | day=true 时仅使用工作时段、休息规则和权重。每段在同一天内，可无序、不可重叠。每段独立计算，空隙归为 gap |
| weights | 未传或空数组时为自由专注。正数权重按任务顺序分配净专注分钟，逐项就近取整，最后一项收余量。每项至少 1 分钟，时间不足返回错误 |

时间均为首日零点起算的分钟，区间左闭右开，结束值可以超出 1440。时刻支持 H:mm 或 HH:mm，24:00 只能作区间终点。成功返回 start、end、focus、rest、skip、gap、segments 和 minutes。每个分段含 type、start、end，类型为 work、break、skip 或 gap。失败仅返回含中文 error 字段的对象。连续排程超过 20,000 次区间推算时终止，避免异常输入占用过多资源。

| 示例 | 起止 | 净专注 | 短休 | 禁排 | 段间休息 | 分配 |
| --- | --- | ---: | ---: | ---: | ---: | --- |
| 上例 | 11:30–14:30 | 110 | 10 | 60 | 0 | 66、44 |
| 改为 day=true | 09:00–17:00 | 315 | 45 | 0 | 120 | 189、126 |

## 验证

从此目录运行 cargo test --locked。测试覆盖跨午夜禁排、重叠与相邻区间、短休抵扣、固定结束、全天空隙、尾段处理、整数与小数权重、无效时间、过长输入、UTF-8 边界和并发调用。组合测试还会逐分钟核对禁排归属、分段连续性和分钟总和。装有 rustfmt 和 Clippy 时可继续检查格式与静态警告。

~~~powershell
cargo fmt --check
cargo clippy --locked --all-targets -- -D warnings
~~~
