# ADR 0002：手写 LibraryImport 互操作，替代 CsWin32

- 状态：已采纳（2026-11-22），偏离规划 5.1

## 背景

规划建议用 CsWin32 源生成器生成 P/Invoke。实现时发现三点：

1. 钩子回调和窗口过程需要 `[UnmanagedCallersOnly]` 函数指针，以避免委托分配和委托被 GC 回收。CsWin32 默认生成委托签名，要关掉 marshaling 才能得到函数指针，而那会改变所有签名的形态。
2. Gestrel 只用到约 90 个 Win32 函数，集中在 `src/Gestrel.Platform.Windows/Native/`，手写的维护成本很低。
3. 开发环境无法访问 NuGet 时，不依赖源生成包的项目仍能完整编译和验证。

## 决定

用 .NET 自带的 `LibraryImport`（编译期生成 marshalling，兼容 AOT）手写声明，名称与 Windows SDK 保持一致。

## 后果

- 新增 API 需要对照文档手写签名。所有 Win32 调用仍然只出现在 Platform 模块。
- 以后如果迁回 CsWin32，只影响 `Native/` 目录。
