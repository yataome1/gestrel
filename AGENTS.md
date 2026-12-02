# AGENTS.md —— 全局约束

本文件是 Gestrel 仓库对**所有贡献者（人类与 AI 编码助手）**的统一约束，优先级仅次于 [项目宪章](specs/000-constitution.md)。

Gestrel 拦截全局鼠标输入，一个缺陷就可能让用户的鼠标失灵。宁可少做，也不要让钩子变慢、让按键卡住或让右键菜单消失。

## 1. 开发流程（SDD，强制）

所有功能与非琐碎修复遵循规格驱动开发：

```
specs/<NNN>-<kebab-name>/
├── spec.md    # 做什么、为什么：需求表（编号、需求、验收标准、验证方式），不写实现细节
├── plan.md    # 怎么做：模块划分、数据流、对宪章的检查
└── tasks.md   # 可勾选任务，编号 Txxx
```

1. 行为变更先改 `spec.md` 并合并，再改代码；编号取 `specs/` 下最大编号 + 1，需求编号沿用 `FR-xx` / `NFR-xx`。
2. `spec.md` 的「验证」列：`auto` 必须有带 `[Trait("Req", "FR-xx")]` 的自动化测试；`manual` 在 [docs/acceptance.md](docs/acceptance.md) 的手工验收矩阵中留记录；`auto+manual` 两者都要。CI 的 `gestrel-replay trace` 会在 `auto` 需求缺少测试时失败。
3. 实现时每完成一个任务就勾选 `tasks.md`；提交信息引用任务号或需求号。
4. 发布候选版按 `docs/acceptance/<版本>.md` 逐项验收，所有 P0 项必须通过。
5. 实现中发现规格不可行时，回头改规格；spec 与代码不一致视为缺陷。修改规格时在文末「修订记录」追加一行。

琐碎修改（错别字、依赖小版本升级、不改行为的重构）可跳过 spec，但需在 PR 中说明。

## 2. 目录约定

| 路径 | 内容 | 规则 |
|---|---|---|
| `src/Gestrel.Core/` | 与平台无关的核心：输入状态机、识别器、规则、配置、本地化 | 目标 `net10.0`，不引用 Windows API，`IsAotCompatible`；输入相关逻辑必须能在 macOS / Linux 上用单元测试跑通 |
| `src/Gestrel.Platform.Windows/` | Win32 封装：低级钩子、`SendInput`、窗口操作、轨迹层、托盘 | P/Invoke 一律手写 `LibraryImport`（ADR 0002），不引入 CsWin32 等生成器 |
| `src/Gestrel.Actions/` | 动作执行 | 外部命令只按配置运行，从不提权；上下文通过 `GESTREL_*` 环境变量传入 |
| `src/Gestrel.Daemon/` | 常驻进程 `Gestrel.exe` | 只在发布时以 Native AOT 编译（`-p:GestrelAot=true`，ADR 0003）；不得引用 `Gestrel.Settings` 或任何依赖反射的库 |
| `src/Gestrel.Settings/` | 设置界面 `Gestrel.Settings.exe`（WPF，依赖 .NET 10 桌面运行时） | 遵守 [设计系统](docs/design-system.md)；只通过 `config.json` 和本地命名管道与常驻进程通信 |
| `tests/` | `Gestrel.Core.Tests`、`Gestrel.Actions.Tests`、`Gestrel.Settings.Tests`、`Gestrel.Integration.Tests`，以及 `corpus/` 手势语料与事件回放 | 集成测试只在 Windows 且 `GESTREL_INTEGRATION=1` 时运行；语料样本不得包含可识别个人的信息 |
| `tools/` | `Gestrel.Replay`（回放、语料评估、需求追溯）、`XunitShim`（离线 xUnit 替身）、`scripts/`（图标生成） | `XunitShim` 只在无法访问 NuGet 时使用（`-p:UseXunitShim=true`），不得进入发布流程 |
| `assets/` | 程序图标、配置文件图标、托盘图标预览 | 由 `tools/scripts/make_icon.py` 生成；折纸隼几何在该脚本、`TrayIcons.cs`、`KestrelIcon.cs` 三处保持一致 |
| `schemas/` | `config.json` 的 JSON Schema | 配置模型变化时同步更新，有测试检查 |
| `packaging/` | Inno Setup 脚本、winget、scoop 清单 | 安装包按用户安装，不要求管理员权限 |
| `docs/` | 架构、配置参考、设计系统、需求矩阵、ADR、使用说明、验收指南 | 功能变化时同步更新使用说明与配置参考 |
| `specs/` | SDD 文档 | |
| `.github/` | CI、发布、CodeQL 工作流，Issue / PR 模板 | |

不新增顶层目录，除非在 spec / plan 中说明理由。

## 3. 代码约束

- 只实现 spec 中要求的内容：不预留扩展点、不加未被要求的配置项、不为一次性代码做抽象。修改范围限于需求所需；沿用现有风格；发现无关问题只记录（Issue），不顺手修改。
- **钩子路径（宪章 2、3）**：`InputStateMachine` 与钩子回调中不做 I/O、不等锁、不分配内存，耗时 p99 ≤ 1 ms，有零分配测试守护；任何异常先卸载钩子、补发被吞掉的按键抬起，拿不准时放行事件。只安装鼠标低级钩子，不安装全局键盘钩子。
- **未拦截即无影响（宪章 4）**：禁用、暂停、全屏、提权窗口、未绑定的组合手势等场景下，行为必须与未安装 Gestrel 完全一致。
- **离线与隐私（宪章 1、5）**：不发起任何网络请求；轨迹只在用户保存为样本时落盘，并归一化存储；按键内容和窗口标题不写日志。
- **注入事件**：本程序注入的事件带 `dwExtraInfo` 标记，不得被自己再次处理；触控与手写笔事件不触发手势。
- **配置**：写文件统一走 `ConfigStore` 的原子写入；模型变化时更新 `ConfigMigrator`、`ConfigValidator`、Schema 与 [配置参考](docs/config-reference.md)；导入含外部命令的配置必须先逐条列出命令请用户确认。
- **用户可见文本**：全部放在 `Localization/Strings.cs`，简体中文与英文必须同时提供（有测试检查）；设置界面不使用 Emoji 和字符图标，按钮文字不加尾部 `…`。
- **体积**：常驻进程保持 Native AOT 单文件、只依赖 .NET 运行库；新增 NuGet 依赖须在 plan 中说明理由、许可与体积影响，并更新 [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md)。
- 代码注释用英文，简洁，在需要时引用需求号（如 `FR-02`）；文档用简体中文。
- 风格由 `.editorconfig` 与 `dotnet format` 强制，构建时警告即错误，AOT 与裁剪分析器始终开启。

## 4. 提交与分支

- 分支：`<NNN>-<kebab-name>`（与 spec 目录同名），修复用 `fix/<描述>`；通过 PR 合并到 `main`。
- 提交信息：[Conventional Commits](https://www.conventionalcommits.org/zh-hans/)，沿用仓库现有的英文写法，如 `feat(recognition): add tangent-direction term (T205, FR-10)`、`fix(settings): …`、`docs(spec): …`。
- 版本：语义化版本。发布时更新 `Directory.Build.props` 的 `<Version>` 与 `CHANGELOG.md`，打 `vX.Y.Z` 标签（候选版为 `vX.Y.Z-rc.N`）；CI 自动构建 x64 与 ARM64 的安装包、免安装版和校验和，并创建 Release 草稿，人工确认后再发布。

## 5. 必须通过的检查

```powershell
dotnet format Gestrel.sln --verify-no-changes
dotnet build Gestrel.sln -c Release
dotnet test tests/Gestrel.Core.Tests -c Release
dotnet test tests/Gestrel.Actions.Tests -c Release
dotnet test tests/Gestrel.Settings.Tests -c Release
dotnet run --project tools/Gestrel.Replay -c Release -- eval tests/corpus --min-accept 0.97 --max-false 0.01
dotnet run --project tools/Gestrel.Replay -c Release -- trace --specs specs --tests tests
dotnet run --project src/Gestrel.Daemon -- --dev   # 按 docs/acceptance.md 手动验证受影响的场景
```

测试项目逐个运行，不要并行：识别耗时和零分配测试在并行时会被其他测试干扰。改动输入或识别逻辑时，另外用 `gestrel-replay replay tests/corpus/events/<文件>.jsonl` 回放事件流；不要在钩子回调里设断点（回调超时会被 Windows 移除），改用 `--no-swallow --verbose` 只观察不拦截。
