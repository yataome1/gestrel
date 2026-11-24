# 003 实现方案

## 设计

- `WildcardMatcher`：纯托管通配符匹配器（无外部依赖）。`Fuzzy = false` 时大小写不敏感精确匹配（进程名兼容 `.exe` 后缀）；`Fuzzy = true` 时支持 `*`（0 或多字符）、`?`（单字符）、`[abc]`/`[a-z]`/`[!abc]` 字符集，并在字符串任意位置子串匹配（等价于 `*pattern*`，带 20 ms 超时保护）。
- `DisabledAppRule`：独立禁用规则（`Target`: `Process` / `WindowClass` / `WindowTitle`、`Pattern`、`Fuzzy`），编译进 `RuleSet` 后优先于程序组判定。
- `AppMatch`：支持 `Process`（`|` 分隔）、`Path`、`WindowClass`、`Title`（及兼容旧版 `TitleRegex`）与 `Fuzzy` 通配符开关。
- `RuleSet.Compile(config)` → 不可变对象，程序组按序匹配且第一个命中生效。
- `HookEnvironment`：在钩子线程上按顶层窗口句柄缓存（32 项，1 s）匹配结果、是否禁用、是否提权及是否为设置程序；学习模式开启时放行对自身窗口与禁用程序的捕获，确保全屏可画。
- 提权判断：`OpenProcessToken` + `TokenElevation`；被拒绝访问时视为提权。自身已提权则不拦截。
- 全屏：`SHQueryUserNotificationState`，或前台窗口覆盖整个显示器且未最大化；由托盘线程每 500 ms 更新。
