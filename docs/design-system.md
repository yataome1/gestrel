# Gestrel 轻量设计系统（Settings UI Design System）

Gestrel 是一个常驻后台的 Windows 效率工具。设置界面的定位是**克制、高信噪比、原生 Fluent 质感**——打开后能快速找到并完成配置，不堆砌花哨装饰，把唯一的视觉焦点留给 **Gestrel 手势轨迹图形**和极少数主操作按钮。

---

## 1. 品牌、三套主题配色与表面层级

- **三套主题配色（`settings.colorScheme`，命名格式 `[颜色][物体][温度]`）**：
  - **蓝晶冰**（`"blue"`，默认 / EN: `Blue Crystal`）：浅色主色 `#0067C0`，深色主色 `#60CDFF`。折纸隼配色 `#0078D4 / #005A9E / #50B8F5 / #003E73`。
  - **青玉温**（`"teal"` / EN: `Teal Jade`）：浅色主色 `#0B7A8A`，深色主色 `#5CCAD6`。折纸隼配色 `#0E8A9C / #0A5E6E / #59C3CE / #073E4B`。
  - **赤陶暖**（`"terra"` / EN: `Warm Terracotta`）：浅色主色 `#C04B25`，深色主色 `#F0997B`。折纸隼配色 `#D85A30 / #993C1D / #F0997B / #712B13`。
- **程序图标与托盘联动**：折纸隼几何在 `tools/scripts/make_icon.py`、`TrayIcons.cs` 与 `KestrelIcon.cs` 三处保持像素级同步。切换「界面主题」时，设置界面强调色、手势缩略图轨迹、窗口标题栏/任务栏图标、关于页徽标及后台托盘图标**同步实时切换**。
- **表面层级（3 级，动态适配 Windows 浅色 / 深色模式）**：
  1. 窗口画布：WPF Fluent 原生背景。
  2. 分组卡片（`SurfaceCard`）：`CornerRadius="8"`、`1px` 细边框（`GestrelBorderBrush`）、柔和卡片底（`GestrelCardBgBrush`）。禁用旧式 Win32 `GroupBox` 压线框。
  3. 轻徽章 / 胶囊（`PillBadge`）：`CornerRadius="10"`、`GestrelSubtleBgBrush`。
- **强调色（Accent）克制原则**：全界面保持中性灰阶，强调色仅用于 3 处——手势轨迹图形、每页最多 1 个 `PrimaryButton`、列表/主题卡片/页签当前选中指示。

---

## 2. 图标体系（全面禁用 Emoji，统一 14 枚单色线性矢量图标）

设置界面与本地化文本**全面禁用 Emoji 与杂散字体符号**（`U+1F300..U+1FAFF`、`U+2600..U+27BF` 及 `Segoe Fluent Icons` 私有字形），全部使用定义在 `App.xaml` 的 `16×16` 网格、`1.45px` 圆角端点单色矢量图标（`MonoIcon` / `MonoIcon12` / `MonoFillIcon` / `MonoFillIcon12`），颜色自动继承 `Foreground` 并随浅色/深色模式适配：

- **作用域与导航**：`IconGlobe`（全局）、`IconBlock`（禁用列表）、`IconWindow`（自定义程序）、`IconGrip`（拖拽手柄）
- **卡片与状态**：`IconLock`（系统只读锁）、`IconMore`（卡片更多操作）
- **编辑与列表操作**：`IconEdit`、`IconTrash`、`IconPlus`、`IconChevronUp`、`IconChevronDown`、`IconClose`
- **关于页与外链**：`IconCopy`（复制版本信息）、`IconExternalLink`（外部链接）

---

## 3. 浅深色文字颜色规范与间距 / 字号 Token

### 3.1 浅色 / 深色文字与前景硬规范（必须严格遵循）

| 语义角色 | 浅色模式 | 深色模式 | 对应 Token / 约束 |
| --- | --- | --- | --- |
| **正文 / 控件文字与单色图标** | `#1A1A1A` | `#F3F3F3` | `GestrelTextBrush`（所有自定义无 `BasedOn` 控件必须显式绑定） |
| **副标题 / 辅助说明文字** | `GestrelTextBrush` (`Opacity=0.68`) | `GestrelTextBrush` (`Opacity=0.68`) | `SettingDesc`、`Hint` |
| **强调文字 / 徽章文字 / 手势轨迹** | `#0067C0` / `#0B7A8A` / `#C04B25` | `#60CDFF` / `#5CCAD6` / `#F0997B` | `GestrelAccentBrush`（深色保持清亮高辨识度） |
| **主按钮（`PrimaryButton`）文字** | `#FFFFFF`（底色同浅色强调色） | `#FFFFFF`（底色 `#0078D4` / `#0D7E8F` / `#C44D26`） | `GestrelPrimaryFgBrush`（满足 WCAG 2.1 AA ≥ 4.5:1） |
| **开关关闭态边框 / 圆点** | `#8C000000` / `#99000000` | `#8CFFFFFF` / `#CCFFFFFF` | `GestrelToggleOffBorderBrush` / `GestrelToggleOffKnobBrush` |

- **严禁**：在 `App.xaml` 中对 `CheckBox` / `RadioButton` 编写 `BasedOn="{StaticResource {x:Type CheckBox}}"`（静态求值会在 Fluent 主题载入前拉回 Win32 Aero2 白框黑字，破坏深色模式）。如需紧凑行内复选框，直接在控件实例上设置 `MinWidth="0"`。

### 3.2 字号与统一控件间距标准（严格基于 4px 网格）

| 维度 | 规范值 | 对应样式 / 用途 |
|---|---|---|
| **字号与字重（Fluent 2 克制规范）** | `22px SemiBold` | **全应用唯一允许加粗处**：关于页 Hero 品牌名 `Gestrel`（对应 Win11 主页电脑名） |
| | `20px Regular` | `PageTitle`：右侧作用域主标题 |
| | `15px Regular` | `SectionTitle`：分区标题、弹窗步骤标题 |
| | `14px Regular` | `SettingTitle` / 列表主名称（手势名、程序组名、规则名） |
| | `13px Regular` | 按钮文字（含 `PrimaryButton` / `SecondaryButton`）、表单输入与标签 |
| | `11–12px Regular` (`Opacity=0.68`) | `SettingDesc` / `Hint` / 徽章 / 状态横幅（**严禁加粗**，避免微软雅黑跳 700 字重发糊） |
| **普通按钮 ↔ 普通按钮** | `8px` | 取消/确定、设为组合键/追加、常用/自定义/清除、导出/导入/打开目录 |
| **图标按钮 ↔ 图标按钮** | `4px` | 绑定行编辑/删除、步骤卡片上移/下移/关闭 |
| **行内文本标签 ↔ 控件** | `8px` | `附带:` ↔ `Ctrl`、输入框 ↔ 单位（`格` / `毫秒`）、`查找工具:` ↔ 靶心 |
| **同行复选框 / 单选框之间** | `16px` | `Ctrl / Alt / Shift / Win`、禁用目标单选、`隐藏窗口 / 等待结束` |
| **同行控件组 ↔ 下一控件组** | `16px` | 「3 格」与「附带：Ctrl Alt Shift」之间 |
| **表单标签列 ↔ 控件列** | `12px` | 所有弹窗 `128px` 标签列与右侧控件之间 |
| **区块 / 页面外边距** | `12px` / `16px` / `16,12` | 区块间距 / 页面与弹窗外边距 / 设置卡片行内边距 |
| **控件统一高度** | `32px` | `PrimaryButton`、`SecondaryButton`、表单 `ComboBox` / `TextBox` |
| **缩略图（3 档）** | `20px` / `32px` / `56px` | 下拉框内联 / 列表行（`36×36` 槽） / 手势库卡片 |
| **列表固定行高** | `36px` / `44px` / `48px` | 作用域列表 / 绑定与禁用行 / 双行手势选择器行（禁用横向滚动条，超长步骤限制 4 步摘要 + 8 步 ToolTip） |

---

## 4. 按钮体系（全项目严格限定 3 级）

所有页面按钮**禁止尾部 `…` 省略号**、**禁止手拼 `+ ` 文本前缀**、**禁止手写 `BorderBrush="{x:Static SystemColors.AccentColorBrush}"`**。

| 样式 Key | 视觉形态 | 尺寸 | 约束 |
|---|---|---|---|
| `PrimaryButton` | 实心强调色填充 + 高对比前景、`Regular` | 高 `32px`，`Padding="16,0"` | **每页 / 每弹窗最多 1 个** |
| `SecondaryButton` | 原生 Fluent 次级按钮、`Regular` | 高 `32px`，`Padding="12,0"` | 常规操作统一外观 |
| `CompactSecondaryButton` | 紧凑次级按钮、`FontSize="12"` | 高 `26px`，`Padding="10,0"` | 仅状态栏撤销、内联提示条 |
| `SubtleIconButton` | 默认透明无框，悬停浮现 `GestrelSubtleHoverBrush` | `30×28`（卡片顶栏 `24×24`） | 行内编辑/删除/上移/下移/更多 |

---

## 5. 核心组件解剖规范

### 5.1 手势库卡片（严格 4 槽位固定网格）

单卡尺寸固定（`152 × 180px`，内边距 `12px`），内部 4 行高度锁死，缺失元素必须保留空占位，绝不借位：

1. **Slot 1 顶栏（`Height="24"`）**：左放类别徽章（高 `20px`）；右**仅放 `IconMore` 菜单按钮**（`24×24 CardMenuIconButton`），无操作时留空。
2. **Slot 2 图形（`Height="68"`）**：居中 `56×56 GestureThumb`（完整保留起笔点与方向箭头，笔触颜色跟随当前主题）。
3. **Slot 3 名称（`Height="22"`）**：居中单行 `13px SemiBold`，超长省略。
4. **Slot 4 底栏（`Height="22"`）**：左放使用计数胶囊（0 处显示浅灰「未使用」）；右**仅放系统只读锁 `IconLock`**（自定义手势留空）。

### 5.2 常规页（Win11 Settings 卡片行）

- 每个分组采用 `SectionTitle` + `SurfaceCard` 包裹多行设置，行间以 `SettingsDivider` 分隔。
- **一行一配置**：左侧标题（`13px SemiBold`）+ 简短说明（`12px Muted`），右侧统一右对齐控件（`ToggleSwitch` / `ComboBox` / 色点与输入框 / 滑块）。
- **「系统与外观」固定顺序**：`界面语言` → `界面颜色`（跟随系统 / 浅色 / 深色）→ `界面主题`（3 张可视化主题卡片：蓝晶冰 / 青玉温 / 赤陶暖）→ `开机自动启动` → `以管理员身份运行`。
- 存在父子开关依赖时（如关闭「显示手势轨迹」），子行自动置灰禁用（`Opacity=0.42`, `IsEnabled=False`）。

### 5.3 关于页（Win11 卡片风，方案 1）

- 与常规页保持相同 `740px` 左对齐卡片宽度：
  1. **顶部品牌 Hero 卡**：`56×56` 实时主题折纸隼 + `Gestrel` + 版本徽章 + 简介 + 右侧「复制版本信息」按钮（`IconCopy`）。
  2. **项目与支持**：`GitHub 开源仓库`、`版本更新日志`、`反馈问题或建议` 三行整行可点外链（`AboutLinkRowButton` + `IconExternalLink`）。
  3. **隐私与开源许可**：`隐私承诺`（右侧「100% 离线」徽章）+ `MIT 开源许可证`（`Copyright © 2026 zhangmian` 可点外链）。
- 界面与托盘菜单均**不提供**「导出诊断包」入口，保持零冗余。

### 5.4 动作步骤编辑器（`ActionsEditor`）与统一弹窗骨架

- 每步为独立 `SurfaceCard`：固定 `32px` 顶栏（`步骤 N` 徽章 + `32px` 动作类型下拉框 + 右侧 `SubtleIconButton` 矢量图标 `IconChevronUp` / `IconChevronDown` / `IconClose`），下栏放参数区。
- 所有弹窗外边距统一 `16px`，表单标签列宽统一 `128px`；底部统一 `1px` 顶分割线 + 左侧摘要/提示 + 右侧 `[取消 SecondaryButton MinWidth=80]` + `8px` + `[确认/保存 PrimaryButton MinWidth=92]`。

### 5.5 列表排序、状态栏与空态

- **统一手势排序**：程序与动作绑定列表、添加/编辑绑定选择器、手势库三处统一采用 `BuiltInGestures.OrderForDisplay`（自定义 A–Z → 6 个 `Right+*` 按键/滚轮组合 → 基础方向 → 折线 → 符号）。
- **底部状态栏**：固定高 `36px`，顶 `1px` 分割线，左状态语义文字，右 `CompactSecondaryButton` 撤销按钮。
- **空态**：统一使用 `EmptyStateText` 居中显示。

---

## 6. 防回归机制

- 所有 XAML 样式与 15 枚矢量图标集中维护在 `src/Gestrel.Settings/App.xaml`。
- `tests/Gestrel.Settings.Tests` 包含两类强制守卫，随 CI 与 Release 自动执行：
  1. **WPF 冒烟测试**（`SettingsSmokeTests`）：覆盖全窗口/全主题（3 套配色 × 浅深色）/双语/空配置与富配置实例化与布局。
  2. **设计系统静态守卫**（`DesignSystemTests`）：自动扫描零 Emoji 违规、按钮样式违规、尾部 `…` 省略号、资源引用完整性、禁用 `GroupBox` 与构造函数事件守卫规范。

---

## 7. 设计评审与示意图规范

凡涉及**新页面设计**或**旧页面调整**，在提出实现方案时必须同步提供关键示意图，经用户确认后再编码落地：
- **新页面设计**：提供能体现核心布局与关键交互逻辑的示意图（无需穷举每个细枝末节步骤）。
- **旧页面调整**：提供修改前/后的对比示意图，直观呈现布局、间距或视觉差异。

---

## 8. 多选列表弹窗规范

- **同级可选项统一入列**：属于同一概念维度的可选项（如「所有程序（全局）」与各个自定义程序组）应放在同一个列表中，特殊项可置顶并用 `PillBadge` 标识，**不得**把单个可选项拆出到顶部卡片并与批量操作按钮混排。
- **对称的三态「全选」列表头**：多选列表的批量选择统一使用置于列表头左侧的三态 `CheckBox`（与下方每行复选框垂直对齐），右侧放 `已选 X / Y 项` 计数，替代冗余的「全选 / 清空」双按钮，确保全选 / 半选 / 全不选状态完全对称。
- **底部摘要不截断**：弹窗默认宽度与摘要文案应保证中英文下关键统计数字完整展示，避免省略号截断核心数字。


