# 005 实现方案

## 设计

- 配置版本升级至 v2（`schemas/config.v2.schema.json`）：移除 `hotkeys`、`hotkeysEnabled`、`pauseHotkey`、`trigger.modifiers`；增加 `settings.bypassKey`、`disabledApps`、`gestures[].builtIn`、`apps[].match.title`、`apps[].match.fuzzy`。
- `ConfigMigrator`：支持 `v0 → v1 → v2` 自动迁移；v1 中的 `disabled: true` 程序组自动转为 `disabledApps`，`hotkeys` 字段静默丢弃，缺失的系统手势自动补齐。
- `ConfigStore`：写临时文件 → 刷盘 → `File.Move(overwrite)` 原子替换；完整配置通过 `ConfigTransfer.ExportAll` / `PreviewImport` 导入导出，导入前执行 `ExternalCommandAudit` 确认（FR-33）。
- 源生成 `ConfigJsonContext`，枚举用 `CamelCaseEnumConverter<T>`，保持 Daemon Native AOT 兼容（ADR 0003）。
- Daemon 用 `FileSystemWatcher` 监听配置目录并防抖 300 ms 重载；配置出错时保留旧配置并在气泡里报行号，修复后弹出「配置已重新加载」通知；正常自动保存静默热加载避免通知刷屏。
- 单实例：Daemon 使用 `Local\Gestrel.Daemon` Mutex + 激活事件；Settings 使用 `Local\Gestrel.Settings` Mutex + 命名管道激活已有窗口或直达学习模式。
