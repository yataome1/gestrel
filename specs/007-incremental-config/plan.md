# 007 增量配置分享与 v1.1.0 体验修复 — 方案

## 模块划分

### 1. 配置模型与 Schema（`src/Gestrel.Core/Config/`、`schemas/`）

- 新增 `ConfigPatch.cs`：定义增量规则包模型 `ConfigPatch`：
  - `Schema` (`$schema`)、`Version` (`2`)、`Kind` (`"patch"`)、`Gestures`（仅被引用的自定义手势）、`Global`（可选，仅当勾选全局绑定时序列化）、`Apps`（选中的程序组列表）。
- 在 `ConfigJsonContext.cs` 注册 `ConfigPatch`（AOT 源生成零反射）。
- 更新 `schemas/config.v2.schema.json`：允许可选 `kind` 字段（`"full"` / `"patch"`），并允许 `kind: "patch"` 时省略 `settings`。

### 2. 增量导出与合并引擎（`src/Gestrel.Core/Config/ConfigPatchTransfer.cs`）

- `IsPatchJson(string json)`：解析顶层 JSON，识别 `kind == "patch"`（或不含 `settings` 且含 `apps`/`global`/`gestures` 的增量文件）。
- `ExportPatch(GestrelConfig source, IEnumerable<string> appNames, bool includeGlobal)`：
  - 深拷贝选中的程序组（按原顺序）及可选的 `global`；
  - 扫描所有导出绑定引用的手势名，仅从 `source.Gestures` 提取其中非内置（`!BuiltIn`）且被引用的自定义手势；
  - 不包含 `settings`、`disabledApps` 与未引用的自定义手势。
- `SerializePatch(ConfigPatch patch)` / `DeserializePatch(string json)`：复用 `ConfigSerializer` 源生成选项，无冗余 `"typeName"` 字段，导入时通过 `ConfigValidator` 验证所有规则与动作。
- `PreviewMerge(GestrelConfig current, ConfigPatch patch)`：返回 `PatchMergePlan`：
  - 归并程序组：优先按等价 `AppMatch`（进程名、窗口类、标题正则忽略大小写规范化比对）匹配现有程序组，其次按组名忽略大小写匹配；未命中则作为新增程序组。
  - 绑定比对：按手势名（忽略大小写）归类为 `Additions`（新增）或 `Conflicts`（与现有同手势冲突，记录本地与导入双方摘要）。
  - 自定义手势比对：缺失的自定义手势进入 `NewGestures`；若本地已有同名非内置手势且模板/样本不同，进入 `GestureConflicts`。
  - 外部命令审计：复用 `ExternalCommandAudit.FindAll(...)` 扫描所有待导入的 `command` / `run` 动作（FR-33）。
- `ApplyMerge(GestrelConfig current, PatchMergePlan plan, Func<PatchBindingConflict, bool> overwriteBinding, Func<PatchGestureConflict, bool> overwriteGesture)`：
  - 基于 `ConfigSerializer.Clone(current)` 返回新配置，绝不修改 `settings`、`disabledApps` 与无关程序组。

### 3. 设置界面交互（`src/Gestrel.Settings/`）

- **导出入口 1（程序组右键菜单）**：`MainWindow.xaml` / `MainWindow.xaml.cs` 在自定义程序组右键菜单增加「导出此程序组」，一键弹出保存对话框导出单组增量 JSON。
- **导出入口 2（常规 → 配置备份）**：新增「导出规则包」按钮，打开 `ExportPatchWindow` 多选弹窗（勾选程序组与可选全局绑定，实时统计选中的规则数与自动附带的自定义手势数）。
- **统一导入入口**：`MainWindow.xaml.cs` 的「导入配置」在读取 `.json` 时先调用 `ConfigPatchTransfer.IsPatchJson`：
  - 若为增量规则包 → 打开 `PatchImportWindow`（沿用 `StrokeItImportWindow` 的 Fluent 2 视觉结构：摘要卡片 + 黄色外部命令确认区 + 三选一冲突策略单选 + 逐项冲突勾选列表）。
  - 若为完整配置 → 保持现有全量导入逻辑不变。
- **`Win + Key` 瞬态录制钩子（`src/Gestrel.Settings/KeyRecorderHook.cs`）**：
  - 仅在 `ActionsEditor` 的按键录制 `TextBox` 获得键盘焦点时调用 `Attach()` 安装线程无关但仅在设置进程内生效的 `WH_KEYBOARD_LL` 钩子；
  - 仅追踪 `Win`/`Ctrl`/`Alt`/`Shift` 修饰键与主键，吞掉 `LWin`/`RWin` 按下/抬起与 `Win + 主键`（防止开始菜单与 Shell 热键触发），通过 `Dispatcher.BeginInvoke` 回写按键文本并自动结束录制；
  - 在 `LostKeyboardFocus`、`Unloaded`、`Window.Closed` 与 `Dispose()` 中无条件调用 `UnhookWindowsHookEx`，零常驻、零分配、零内存滞留；
  - 回调中不执行 I/O、不锁、任何异常立即放行并卸载钩子。
- **文案统一（FR-48）**：更新 `Strings.cs` 中 `S.About.Tagline`（EN & ZH）、`README.md`、`README.en.md`、`docs/user-guide/` 与 `docs/design-system.md`。

## 对项目宪章的检查

- **离线与隐私（宪章 1、5）**：增量配置纯本地 JSON 文件，不发起任何网络请求；导入含外部命令时严格执行 FR-33 逐条列出确认。
- **钩子路径与低内存（宪章 2、3）**：常驻守护进程 `Gestrel.exe` 不新增任何键盘钩子与内存开销；设置进程 `Gestrel.Settings.exe` 的 `WH_KEYBOARD_LL` 严格限定在按键录制框聚焦期间，失焦即卸载，不驻留。
- **体积与依赖**：不引入任何新的 NuGet 依赖，零反射，兼容 Native AOT。
