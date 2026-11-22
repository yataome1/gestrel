# 004 实现方案

## 设计

- `ActionRunner` 只依赖 `IWindowService` / `IInputInjector` / `IShellLauncher`，可在任何平台单测。
- `ActionDispatcher`：单个后台线程，按顺序执行；失败时中止序列，并通过托盘通知。
- 键盘类动作先激活手势目标窗口（FR-20）。激活前注入一个掩码键，以取得前台权限。
- 发送组合键前，释放用户仍按着、但组合键用不到的修饰键（例如热键 Ctrl+Alt+K 触发 Ctrl+W 时，先释放 Alt）。
- 外部命令：`UseShellExecute=false`，保证不提权并能设置环境变量；`wait=true` 时非零退出码算失败；超时后结束整个进程树。
