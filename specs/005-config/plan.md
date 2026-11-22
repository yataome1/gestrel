# 005 实现方案

## 设计

- `ConfigStore`：写临时文件 → 刷盘 → 备份当前文件 → `File.Move(overwrite)` 原子替换；保留 10 份备份。
- `ConfigSerializer.Parse`：先解析为 `JsonNode`，按 `version` 迁移；当前版本直接从文本反序列化，以保留行号；然后语义校验。
- 源生成 `ConfigJsonContext`，枚举用 `CamelCaseEnumConverter<T>`，让 Daemon 可以 Native AOT 编译（ADR 0003）。
- Daemon 用 `FileSystemWatcher` 监视配置并防抖 300 ms，在托盘线程重载；重载失败时保留旧配置，并在气泡里显示行号。
