# 架构

两个可执行文件。`Gestrel.exe` 常驻，只包含钩子、识别和动作，Native AOT 编译。`Gestrel.Settings.exe` 按需启动，是 WPF 界面。两者之间只通过 `%AppData%\Gestrel\config.json` 交互。

## 模块

| 模块 | 目标框架 | 职责 |
| --- | --- | --- |
| `Gestrel.Core` | net10.0 | 预处理与识别、输入状态机、热键匹配、规则、配置模型/迁移/存储、引擎、本地化 |
| `Gestrel.Platform.Windows` | net10.0-windows | 低级钩子、SendInput、窗口/进程查询、DPI、轨迹浮层、托盘、自启；全部 Win32 调用 |
| `Gestrel.Actions` | net10.0 | 内置动作、序列、外部命令、动作工作线程 |
| `Gestrel.Daemon` | net10.0-windows | 组装、单实例、日志、热加载、看门狗、诊断包 |
| `Gestrel.Settings` | net10.0-windows (WPF) | 手势库与学习、程序规则、动作与热键编辑、导入导出 |
| `tools/Gestrel.Replay` | net10.0 | 事件流回放、配置校验、语料生成与评测、需求追溯 |

## 线程与数据流

```text
 钩子线程 (LowLevelHooks)            引擎线程 (EngineThread)                  动作线程
 WH_MOUSE_LL / WH_KEYBOARD_LL        GestureEngine                             ActionDispatcher
   │ 解码为 RawInput                    │ Pressed → 取起点处顶层窗口 (FR-20)      │ ActionRunner
   │ InputStateMachine.Process ──┐      │ Point   → 轨迹浮层 + 实时提示          │  SendInput / 窗口操作
   │   ↳ Pass / Swallow          │      │ Ended   → 识别 → RuleSet → 派发 ──────►│  外部命令 (超时)
   │   ↳ EngineEvent ──► SPSC 环形缓冲 ─►│ Replay* → SendInput 回放点击
   │ (零分配, p99 ≤ 1 ms)               │ HotkeyFired → 前台窗口 → 派发
 托盘线程 (TrayHost, 主线程)
   托盘图标/菜单、暂停热键、看门狗 1 s、全屏检测 500 ms、配置热加载、会话/电源事件
```

热键不经过手势识别，由状态机直接交给规则匹配。设置程序与常驻进程之间只有配置文件这一个接口。

## 关键不变量

- 钩子回调只读事件、做出判定、写入预分配的无锁队列；单元测试断言零分配（`Processing_events_allocates_nothing`）。
- Gestrel 注入的每个事件都带 `dwExtraInfo = 0x47535452` 标记，钩子据此放行，避免自激。
- 修饰键的按下从不吞掉。被吞掉的 Win/Alt 抬起登记在 `OutstandingReleases` 中；崩溃路径会先卸钩子，再补发这些抬起。
- 常驻进程是 Per-Monitor V2 DPI 感知，所有坐标都是物理像素；轨迹浮层按显示器各建一个分层窗口。
