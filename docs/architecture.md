# 架构

两个可执行文件。`Gestrel.exe` 常驻，只包含鼠标低级钩子、手势识别和动作执行，Native AOT 编译。`Gestrel.Settings.exe` 按需启动，是 WPF 四页签设置界面（含全局学习模式浮动小窗）。两者平时通过 `%AppData%\Gestrel\config.json` 交互；仅在开启「学习模式」时通过本机命名管道（`Gestrel.Learn`）实时传输归一化手势笔迹与候选项。

## 模块

| 模块 | 目标框架 | 职责 |
| --- | --- | --- |
| `Gestrel.Core` | net10.0 | 预处理与识别、输入状态机、规则与通配符匹配、配置模型/迁移/存储、引擎、诊断包脱敏、本地化 |
| `Gestrel.Platform.Windows` | net10.0-windows | 低级鼠标钩子、SendInput、窗口/进程查询、DPI、轨迹浮层、托盘、自启；全部 Win32 调用 |
| `Gestrel.Actions` | net10.0 | 内置动作、序列、外部命令、动作工作线程 |
| `Gestrel.Daemon` | net10.0-windows | 组装、单实例、日志、热加载、看门狗、学习模式本机命名管道服务 |
| `Gestrel.Settings` | net10.0-windows (WPF) | 四页签设置界面、选项化动作编辑器、靶心窗口查找工具、带方向箭头的手势库、全局学习模式小窗、实时自动保存 |
| `tools/Gestrel.Replay` | net10.0 | 事件流回放、配置校验、语料生成与评测、需求追溯 |

## 线程与数据流

```text
 钩子线程 (LowLevelHooks)            引擎线程 (EngineThread)                  动作线程
 WH_MOUSE_LL（纯鼠标钩子）            GestureEngine                             ActionDispatcher
   │ 解码为 RawInput                    │ Pressed → 取起点处顶层窗口 (FR-20)      │ ActionRunner
   │ InputStateMachine.Process ──┐      │ Point   → 轨迹浮层 + 实时提示(贴边夹紧)  │  SendInput / 窗口操作
   │   ↳ Pass / Swallow          │      │ Ended   → 识别 → RuleSet → 派发 ──────►│  外部命令 (超时)
   │   ↳ EngineEvent ──► SPSC 环形缓冲 ─►│         ↳ 学习模式 → LearningBridge ──► Gestrel.Settings
   │ (零分配, p99 ≤ 1 ms)               │ Replay* → SendInput 回放点击
 托盘线程 (TrayHost, 主线程)
   托盘图标/菜单、看门狗 1 s、全屏检测 500 ms、配置热加载、会话/电源事件
```

## 关键不变量

- 仅安装 `WH_MOUSE_LL`（无键盘钩子）；Esc 取消与临时禁用键通过非侵入式 `GetAsyncKeyState` 读取。
- 钩子回调只读事件、做出判定、写入预分配的无锁队列；单元测试断言零分配（`Processing_events_allocates_nothing`）。
- Gestrel 注入的每个事件都带 `dwExtraInfo = 0x47535452` 标记，钩子据此放行，避免自激。
- 学习模式由本机命名管道（`PipeOptions.CurrentUserOnly`）维持会话；关闭学习窗口或进程异常退出时管道断开，常驻进程立即自动退出学习模式。
- 常驻进程是 Per-Monitor V2 DPI 感知，所有坐标都是物理像素；轨迹浮层按显示器各建一个分层窗口，实时提示自动夹紧在显示器边界内。
