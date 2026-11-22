# 007 实现方案

## 设计

- 与鼠标共用 `InputStateMachine`：按物理左右键位跟踪修饰键状态，在非修饰键按下时解析组合。
- 命中：吞掉按下及其自动重复与抬起；若组合含 Win/Alt，吞掉它们之后的抬起，由引擎依次注入“掩码键按下/抬起 + 原键抬起”，并用 `OutstandingReleases` 位掩码供故障安全路径补发。
- 解析：`HookEnvironment` 取前台窗口 → 缓存的 `CompiledApp` → `RuleSet.TryResolveHotkey`（无分配）。
- 暂停热键单独用 `RegisterHotKey`，热键功能关闭时也能用。
