# ADR 0003：常驻进程 Native AOT，设置程序依赖框架

- 状态：已采纳（2026-11-22），修改规划 5.1“自包含发布”

## 背景

本地工具希望在功能不打折的前提下尽量小。估算（尚未在 Windows 上实测，以 CI 产物为准）：

| 方式 | 体积（单架构） |
| --- | --- |
| 规划原方案：两个程序都自包含发布 | 解压后约 160–200 MB，zip 约 60–70 MB |
| Daemon 用 Native AOT，Settings 依赖框架 | Daemon 约 4–6 MB，Settings 约 1–2 MB，安装包约 5–8 MB |

## 决定

- `Gestrel.exe`（Daemon）：`PublishAot`，`OptimizationPreference=Size`，单文件，不依赖 .NET 运行时。
- `Gestrel.Settings.exe`：WPF 不支持裁剪和 AOT，所以依赖框架发布，需要 .NET 10 Desktop Runtime。安装包检测到缺失时提示安装；winget 清单声明这个依赖。
- 为满足 AOT：配置 JSON 改用源生成（`ConfigJsonContext`），不使用反射；Core、Platform、Actions 声明 `IsAotCompatible`，Daemon 开启 AOT 和裁剪分析器，警告视为错误。

## 后果

- 手势功能不依赖任何运行时。只有打开设置界面才需要 .NET 运行时。
- 常驻内存更低，没有 JIT，GC 堆更小，钩子路径更可预测。
- `PublishAot` 只在发布时打开（`-p:GestrelAot=true`），因为它会在还原阶段引入 ILCompiler 包；日常构建靠分析器保证兼容。
- 如果用户更想要开箱即用、不依赖运行时的包，可以把 Settings 改为自包含发布，体积回到约 60–70 MB，代码不需要改动。
