# 001 实现方案

## 设计

- `Gestrel.Core.Input.InputStateMachine`：纯逻辑鼠标状态机（Idle、Pressed、Drawing、Cancelled、PassThrough），输入为 `RawInput` 结构体，输出为 Pass 或 Swallow，并向引擎投递 `EngineEvent`。时间由事件携带，便于假时钟回放。
- 触发与临时禁用键：仅处理配置的触发键（默认右键）；按下触发键时检查 `RawInput.Modifiers` 是否包含 `BypassModifier`（默认 Ctrl，可选 Ctrl/Alt/Shift），若按住则直接放行（`HookDecision.Pass`）。
- 阈值：`MoveThresholdDip × 显示器 DPI 缩放`（默认 12 DIP），在按下时由 `IInputEnvironment.QueryTarget` 给出。
- 点击回放：按下时吞掉；抬起时没有超过阈值，就投递 `ReplayClick`，由引擎线程用 `SendInput` 注入一次完整点击，注入事件带 `dwExtraInfo = 0x47535452` 标记。
- 原生拖拽：在 Pressed 状态下超时（默认 500 ms）后才首次越过阈值，投递 `ReplayDown`，进入 PassThrough。
- 取消：绘制中按 Esc（引擎在点事件与抬起时轮询 `GetAsyncKeyState`，无需安装键盘钩子）或其他鼠标键即取消。
- `Gestrel.Platform.Windows.Hooks.LowLevelHooks`：专用线程 + 消息循环，仅安装 `WH_MOUSE_LL`，`[UnmanagedCallersOnly]` 回调（无委托分配），记录延迟直方图。
- `OverlayRenderer`：每屏独立分层窗口绘制轨迹；实时提示框坐标按光标所在显示器边界夹紧，防止在右/下边缘裁切。
- 看门狗（Daemon，1 s）：系统最近输入时间明显新于钩子最近事件且光标移动过 → 重装；睡眠唤醒、会话解锁时也重装。Pressed/Drawing 超过 5 s 无事件 → `RequestReset`。
- 跨线程：钩子线程 → `SpscRingBuffer<EngineEvent>`（8192，无锁）→ 引擎线程（`MsgWaitForMultipleObjectsEx` 休眠）。
