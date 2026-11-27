# Gestrel 轻量设计系统（Settings UI Design System）

Gestrel 是一个常驻后台的 Windows 11 效率工具。设置界面的定位是**克制、高信噪比、原生 Windows 11 Fluent 质感**——打开后能快速找到并完成配置，不堆砌花哨装饰，把唯一的视觉焦点留给 **Gestrel 手势轨迹图形**和极少数主操作按钮。

---

## 1. 品牌与表面层级

- **程序图标**：Fluent 蔚蓝折纸隼（`#0078D4` / `#005A9E` / `#50B8F5` / `#003E73`，底板 `#EAF4FC`），由 `tools/scripts/make_icon.py` 生成并与 `TrayIcons.cs` 保持像素级同步。
- **表面层级（3 级，动态适配 Windows 11 浅色 / 深色模式）**：
  1. 窗口画布：WPF Fluent 原生背景。
  2. 分组卡片（`SurfaceCard`）：`CornerRadius="8"`、`1px` 细边框（`GestrelBorderBrush`）、柔和卡片底（`GestrelCardBgBrush`）。禁用旧式 Win32 `GroupBox` 压线框。
  3. 轻徽章 / 胶囊（`PillBadge`）：`CornerRadius="10"`、`GestrelSubtleBgBrush`。
- **强调色（Accent）克制原则**：全界面保持中性灰阶，强调色仅用于 3 处——手势轨迹图形、每页最多 1 个 `PrimaryButton`、列表/页签当前选中指示。

---

## 2. 间距、字号与尺寸 Token

全部基于 **4px 网格**，禁止在页面 XAML 中随意手写杂乱数值：

| 维度 | 规范值 | 对应样式 / 用途 |
|---|---|---|
| **字号（4 级）** | `18px SemiBold` | `PageTitle`：右侧作用域主标题 |
| | `14px SemiBold` | `SectionTitle`：分区标题、弹窗步骤标题 |
| | `13px Regular`（主项 `SemiBold`） | 正文、表单标签、列表主名称 |
| | `12px Regular` (`Opacity=0.68`) | `Caption` / `Hint`：副标题、说明、统计计数 |
| **间距（4 档）** | `8px` | 同行按钮间距、卡片行内元素间距、表单行距 |
| | `12px` | 区块间距、工具栏下边距 |
| | `16px` | 页面边距、所有弹窗外边距 |
| | `16,12` | 设置卡片行内边距 |
| **控件统一高度** | `32px` | `PrimaryButton`、`SecondaryButton`、表单 `ComboBox` / `TextBox` |
| **缩略图（3 档）** | `20px` / `32px` / `56px` | 下拉框内联 / 列表行（`36×36` 槽） / 手势库卡片 |
| **列表固定行高** | `36px` / `44px` / `48px` | 作用域列表 / 绑定与禁用行 / 双行手势选择器行 |

---

## 3. 按钮体系（全项目严格限定 3 级）

所有页面按钮**禁止尾部 `…` 省略号**、**禁止手拼 `+ ` 文本前缀**、**禁止手写 `BorderBrush="{x:Static SystemColors.AccentColorBrush}"`**。

| 样式 Key | 视觉形态 | 尺寸 | 约束 |
|---|---|---|---|
| `PrimaryButton` | 实心强调色填充 + 高对比前景、`SemiBold` | 高 `32px`，`Padding="16,0"` | **每页 / 每弹窗最多 1 个** |
| `SecondaryButton` | 原生 Fluent 次级按钮、`Regular` | 高 `32px`，`Padding="12,0"` | 常规操作统一外观 |
| `CompactSecondaryButton` | 紧凑次级按钮、`FontSize="12"` | 高 `26px`，`Padding="10,0"` | 仅状态栏撤销、内联提示条 |
| `SubtleIconButton` | 默认透明无框，悬停浮现 `GestrelSubtleHoverBrush` | `30×28`（卡片顶栏 `24×24`） | 行内编辑/删除/上移/下移/更多 |

---

## 4. 核心组件解剖规范

### 4.1 手势库卡片（严格 4 槽位固定网格）

单卡尺寸固定（`152 × 176px`，内边距 `12px`），内部 4 行高度锁死，缺失元素必须保留空占位，绝不借位：

1. **Slot 1 顶栏（`Height="24"`）**：左放类别徽章（高 `20px`）；右**仅放 `⋯` 菜单按钮**（`24×24 SubtleIconButton`），无操作时留空。
2. **Slot 2 图形（`Height="68"`）**：居中 `56×56 GestureThumb`（完整保留起笔点与方向箭头）。
3. **Slot 3 名称（`Height="22"`）**：居中单行 `13px SemiBold`，超长省略。
4. **Slot 4 底栏（`Height="22"`）**：左放使用计数胶囊（0 处显示浅灰「未使用」）；右**仅放系统只读锁 `🔒`**（自定义手势留空）。

### 4.2 常规页（Win11 Settings 卡片行）

- 每个分组采用 `SectionTitle` + `SurfaceCard` 包裹多行设置，行间以 `SettingsDivider` 分隔。
- **一行一配置**：左侧标题（`13px SemiBold`）+ 简短说明（`12px Muted`），右侧统一右对齐控件（`ToggleSwitch` / `ComboBox` / 色点与输入框 / 滑块）。
- 存在父子开关依赖时（如关闭「显示手势轨迹」），子行自动置灰禁用（`Opacity=0.42`, `IsEnabled=False`）。

### 4.3 动作步骤编辑器（`ActionsEditor`）

- 每步为独立 `SurfaceCard`：固定 `32px` 顶栏（`步骤 N` 徽章 + `32px` 动作类型下拉框 + 右侧 `SubtleIconButton` `↑ ↓ ✕`），下栏放参数区。切换任何动作类型顶栏高度和位置保持不变。

### 4.4 统一弹窗骨架

- 所有弹窗外边距统一 `16px`，表单标签列宽统一 `128px`。
- 底部统一 `1px` 顶分割线 + 左侧摘要/提示 + 右侧 `[取消 SecondaryButton MinWidth=80]` + `8px` + `[确认/保存 PrimaryButton MinWidth=92]`。

### 4.5 列表排序、状态栏与空态

- **统一手势排序**：程序与动作绑定列表、添加/编辑绑定选择器、手势库三处统一采用 `BuiltInGestures.OrderForDisplay`（自定义 A–Z → 6 个 `Right+*` 按键/滚轮组合 → 基础方向 → 折线 → 符号）。
- **底部状态栏**：固定高 `36px`，顶 `1px` 分割线，左状态语义文字，右 `CompactSecondaryButton` 撤销按钮。
- **空态**：统一使用 `EmptyStateText` 居中显示。

---

## 5. 防回归机制

- 所有 XAML 样式 Token 集中维护在 `src/Gestrel.Settings/App.xaml`。
- `tests/Gestrel.Settings.Tests` 包含两类强制守卫，随 CI 与 Release 自动执行：
  1. **WPF 冒烟测试**（`SettingsSmokeTests`）：覆盖全窗口/全主题/双语/空配置与富配置实例化与布局。
  2. **设计系统静态守卫**（`DesignSystemTests`）：自动扫描按钮样式违规、尾部 `…` 省略号、资源引用完整性与构造函数事件守卫规范。
