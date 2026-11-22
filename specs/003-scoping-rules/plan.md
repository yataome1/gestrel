# 003 实现方案

## 设计

- `RuleSet.Compile(config)` → 不可变对象，带全局递增 `Generation`。热键事件携带生成号，配置热加载后，旧事件会被丢弃。
- 匹配条件取 AND；进程名可用 `|` 列出多个，且忽略 `.exe` 后缀。
- `HookEnvironment` 在钩子线程上按顶层窗口句柄缓存（32 项，1 s）匹配结果、是否提权和是否为设置程序；未命中时才查询进程，这时会分配内存，但很少发生。
- 提权判断：`OpenProcessToken` + `TokenElevation`；被拒绝访问时视为提权。自身已提权则不拦截。
- 全屏：`SHQueryUserNotificationState`，或前台窗口覆盖整个显示器且未最大化；由托盘线程每 500 ms 更新。
