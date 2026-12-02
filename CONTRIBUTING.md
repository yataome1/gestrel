# 贡献指南

感谢你对 Gestrel 的关注！Gestrel 拦截全局鼠标输入，对可靠性的要求很高。提交代码前请先阅读：

1. [项目宪章](specs/000-constitution.md) —— 不可违背的核心原则
2. [AGENTS.md](AGENTS.md) —— 开发流程、目录约定、代码与提交规范

## 开发环境

- Windows 11 x64 或 ARM64、Git
- .NET 10 SDK（版本固定在 `global.json`）
- Visual Studio 2022、Rider 或 VS Code 任选；发布 Native AOT 版本需要 Visual Studio 2022 生成工具（“使用 C++ 的桌面开发”）
- 打安装包需要 [Inno Setup 6.7](https://jrsoftware.org/isdl.php)（CI 固定为 6.7.1，与仓库中的简体中文翻译文件匹配）

核心库（`Gestrel.Core`）与动作库的单元测试在 macOS / Linux 上也能运行，适合只改识别或规则逻辑时使用；钩子、托盘、设置界面只能在 Windows 上运行。

```powershell
git clone https://github.com/yataome1/gestrel.git
cd gestrel
dotnet build
dotnet run --project src/Gestrel.Daemon -- --dev
```

常用命令：

| 命令 | 作用 |
|---|---|
| `dotnet build` | 构建整个解决方案（警告即错误，AOT 与裁剪分析器开启） |
| `dotnet test tests/Gestrel.Core.Tests` | 核心单元测试（另有 `Gestrel.Actions.Tests`、`Gestrel.Settings.Tests`，请逐个运行） |
| `$env:GESTREL_INTEGRATION="1"; dotnet test tests/Gestrel.Integration.Tests` | 桌面集成测试：会真实移动鼠标、创建窗口，运行期间不要操作 |
| `dotnet format Gestrel.sln` | 自动格式化；`--verify-no-changes` 为 CI 检查 |
| `dotnet run --project tools/Gestrel.Replay -- eval tests/corpus` | 语料评估：识别正确率与误触发率 |
| `dotnet run --project tools/Gestrel.Replay -- trace --specs specs --tests tests` | 需求追溯：检查每条 `auto` 需求都有测试 |
| `dotnet run --project tools/Gestrel.Replay -- replay tests/corpus/events/<文件>.jsonl` | 回放事件流，离线调试输入逻辑 |
| `dotnet run --project src/Gestrel.Daemon -- --dev` | 开发运行：使用 `%AppData%\Gestrel-dev` 和独立的单实例名，可与已安装的版本同时运行 |
| `dotnet publish src/Gestrel.Daemon -c Release -r win-x64 -p:GestrelAot=true -o out/app` | 发布 Native AOT 常驻进程 |
| `dotnet publish src/Gestrel.Settings -c Release -r win-x64 --self-contained false -o out/app` | 发布设置界面 |

调试：

- **不要在钩子回调里设断点。** 回调卡住会被 Windows 移除，鼠标随之卡顿。请用事件回放调试输入逻辑，或用 `--no-swallow --verbose` 启动常驻进程：只记录判定，不拦截任何输入。
- 日志在 `%LocalAppData%\Gestrel\logs\`（`--dev` 时为 `Gestrel-dev`）。
- 无法访问 NuGet 时，单元测试可以改用仓库自带的 xUnit 替身：`dotnet build tests/Gestrel.Core.Tests -p:UseXunitShim=true`，然后直接运行生成的程序。

## 提交新功能

1. 先开 Issue 讨论需求。
2. 按 AGENTS.md 第 1 节新建或修改 `specs/<NNN>-<name>/spec.md`，在 PR 中先评审规格。
3. 规格通过后补充 `plan.md`、`tasks.md`，再实现；每个测试用 `[Trait("Req", "FR-xx")]` 标明它验证的需求。
4. PR 需通过 CI，并填写 PR 模板中的检查清单。
5. 用户可见的变更写入 `CHANGELOG.md` 的 Unreleased；修改 `README.md` 时同步修改英文版 `README.en.md`。

## 贡献手势样本

真实用户的手势样本对提升识别率最有帮助，格式与录制方法见 [tests/corpus/README.md](tests/corpus/README.md)。样本只包含轨迹坐标，不得包含任何能识别你身份的信息。

## 授权与 DCO

- 你提交的代码、文档和素材按本项目的 [MIT 许可证](LICENSE) 提供。
- 每个提交须带 `Signed-off-by`，表示你同意 [开发者原创声明（DCO 1.1）](https://developercertificate.org/)：你有权按上述许可提交这些内容。用 `git commit -s` 自动添加。
- 不要提交来源不明、或许可与 MIT 不兼容的代码、图标、图片等内容；引入第三方内容时在 PR 中说明来源与许可，并更新 [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md)。

## 报告问题

使用 Issue 模板，提供 Gestrel 版本与架构（设置 →「关于」→ 复制版本信息）、Windows 版本、复现步骤，以及在哪个程序中出现。能用 `--verbose` 复现时，附上 `%LocalAppData%\Gestrel\logs\` 中的日志（日志不含轨迹坐标、窗口标题和输入内容）。

安全问题请参考 [SECURITY.md](SECURITY.md)，不要公开提交。
