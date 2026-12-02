<p align="center"><img src="assets/gestrel-256.png" width="96" alt="Gestrel"></p>

<h1 align="center">Gestrel</h1>

<p align="center">轻量、纯粹的鼠标手势工具 · Windows 11 x64 / ARM64</p>

<p align="center">
  <a href="https://github.com/yataome1/gestrel/actions/workflows/ci.yml"><img src="https://github.com/yataome1/gestrel/actions/workflows/ci.yml/badge.svg" alt="CI"></a>
  <a href="LICENSE"><img src="https://img.shields.io/badge/license-MIT-blue.svg" alt="MIT"></a>
</p>

<p align="center">简体中文 | <a href="README.en.md">English</a></p>

按住右键在屏幕任意位置画一笔，Gestrel 就对光标下的窗口执行对应的动作：关闭、最小化、后退、刷新、切换标签页、调节音量……单击右键时菜单照常弹出。

## 特性

- **开箱即用**：49 个内置手势，包括 43 个单笔手势（方向、折线、往返、圆圈、字母 `A`–`Z` 等）和 6 个右键组合手势（右键 + 左键 / 中键 / 侧键 / 滚轮），无需训练；浏览器、资源管理器、Excel、VS Code 有预设的专用动作
- **学习模式**：演示每个手势的画法并照着临摹练习；在屏幕任意位置画一笔，显示最接近的手势和相似度；连续画 3 次即可新建手势，和已有手势太像时会提示冲突
- **按程序配置**：程序组可以有自己的手势绑定，并选择是否同时使用全局手势；「禁用的程序」支持靶心拖拽抓取窗口，按进程名、窗口类或标题匹配，支持通配符（`*`、`?`、`[abc]`）
- **丰富的动作**：按键组合（含鼠标按键、横竖滚轮和滚动次数）、窗口操作（最大化、最小化、关闭、移到下一个显示器）、媒体键、动作序列，以及带上下文环境变量的外部命令
- **小巧**：常驻的 `Gestrel.exe` 是几 MB 的 Native AOT 单文件，只安装鼠标低级钩子，不需要 .NET 运行时；设置界面单独运行，关闭后不占内存
- **稳健**：钩子回调零分配、不阻塞，钩子被系统移除后自动重装；按住 `Ctrl`（可改为 `Alt` / `Shift`）临时放行手势；全屏程序自动禁用；任何异常都不会让鼠标或键盘卡住
- **完全离线**：不联网、无遥测、无账号；轨迹只在你保存为样本时写入配置，并且只保存归一化后的形状
- **适配 Windows 11**：混合 DPI 多显示器、x64 与 ARM64；浅色 / 深色 / 跟随系统，三套界面主题，托盘图标同步变色；简体中文与英文界面
- **配置可读**：带版本号的 JSON 配置并附 Schema，修改实时保存、热加载，可撤销；可导入 StrokeIt 的 `.cfg` 配置；便携版把配置放在程序目录

## 安装

从 [Releases](https://github.com/yataome1/gestrel/releases) 下载：

- `Gestrel-x.y.z-win-x64-setup.exe` —— 安装版（按用户安装，不需要管理员权限，可选开机自启）
- `Gestrel-x.y.z-win-x64-portable.zip` —— 免安装版，解压即用，配置保存在程序目录
- `Gestrel-x.y.z-win-arm64-setup.exe` / `Gestrel-x.y.z-win-arm64-portable.zip` —— ARM64 设备（如 Copilot+ PC）使用

系统要求：

- Windows 11 22H2 及以上，x64 或 ARM64；不支持 Windows 10 和 32 位系统
- 手势功能不依赖任何运行时。设置界面需要 [.NET 10 桌面运行时](https://dotnet.microsoft.com/download/dotnet/10.0)（约 55 MB，各程序共用）；没有时安装版会在结束时提示下载

> 安装包未做代码签名，首次运行时 Windows SmartScreen 可能提示“Windows 已保护你的电脑”，点“更多信息”，再选择“仍要运行”即可。

### 核对下载的文件

安装文件没有代码签名。第一次放行之前，可以先核对下载的文件：

- **校验和**：每种架构有一个 `SHA256SUMS-win-<架构>.txt`。把它和安装文件下载到同一个文件夹，然后在 PowerShell 中执行：

  ```powershell
  Select-String (Get-FileHash .\Gestrel-x.y.z-win-x64-setup.exe).Hash .\SHA256SUMS-win-x64.txt
  ```

  输出对应的文件名即一致，没有输出则不一致。
- **构建证明**：确认文件由本仓库的发布流程从公开的提交构建。仓库公开后提供：安装 [GitHub CLI](https://cli.github.com/) 后执行 `gh attestation verify <文件名> --repo yataome1/gestrel`。

校验和能发现下载损坏或途中被替换，构建证明能确认文件确实出自本仓库。两者都不能代替代码签名，第一次运行仍需按上面的步骤放行。

## 默认手势

按住右键画出下列形状后松开。在设置的「程序与动作」中可以修改、增加或按程序覆盖。

| 手势 | 全局动作 | 浏览器中 |
|---|---|---|
| ← / → | 后退 / 前进 | 同左 |
| ↑ / ↓ | 最大化或还原 / 最小化 | 同左 |
| ↓→ | 关闭窗口 | 关闭标签页 |
| ↑↓ | 刷新（`F5`） | 同左 |
| →↓ | 移到下一个显示器 | 同左 |
| ↑← / ↓← | 到开头（`Home`）/ 到结尾（`End`） | 上一个标签页 / 到结尾 |
| ↑→ | — | 下一个标签页 |
| ←↑ / →↑ | — | 重新打开关闭的标签页 / 新建标签页 |
| 顺时针圈 / 逆时针圈 | 音量 + / − | 同左 |

常用操作：

| 操作 | 方法 |
|---|---|
| 放弃正在画的手势 | `Esc`，或按一下左键 |
| 临时放行（照常右键拖动） | 按住 `Ctrl` 再按右键；可在设置中改为 `Alt` / `Shift` |
| 程序自己的右键拖拽 | 按住右键静止约半秒再拖动 |
| 暂停 / 恢复 | 单击托盘图标 |
| 学习模式、设置、配置文件夹 | 右键单击托盘图标 |

更多说明见 [使用说明](docs/user-guide/README.zh-CN.md) 和 [配置参考](docs/config-reference.md)。

## 已知限制

- 未提权运行时，手势在管理员权限的窗口（如任务管理器）中无效，这是 Windows 的限制。需要时在设置中开启“以管理员身份运行”。
- 读取原始输入的游戏不受支持；全屏程序默认自动禁用手势。
- StrokeIt 配置导入会跳过 Gestrel 没有对应项的手势和插件动作，导入前会列出跳过的条目和其中的外部程序。

## 从源码构建

需要 Windows 11、.NET 10 SDK（版本固定在 `global.json`）；发布 Native AOT 版本还需要 Visual Studio 2022 生成工具（“使用 C++ 的桌面开发”）。详见 [CONTRIBUTING.md](CONTRIBUTING.md)。

```powershell
dotnet build                                          # 构建（警告即错误）
dotnet test                                           # 单元测试；集成测试需设置 GESTREL_INTEGRATION=1
dotnet run --project src/Gestrel.Daemon -- --dev      # 开发运行，使用独立的配置目录
dotnet publish src/Gestrel.Daemon -c Release -r win-x64 -p:GestrelAot=true -o out/app   # Native AOT 常驻进程
dotnet publish src/Gestrel.Settings -c Release -r win-x64 --self-contained false -o out/app  # 设置界面
```

安装包由 [packaging/installer/gestrel.iss](packaging/installer/gestrel.iss)（Inno Setup 6）生成；推送 `vX.Y.Z` 标签后，CI 自动构建 x64 与 ARM64 的安装包、免安装版和校验和，并创建 Release 草稿。

## 项目结构

```
├── .github/                    CI、发布与 CodeQL 工作流，Issue / PR 模板
├── assets/                     程序图标、配置文件图标、托盘图标预览与图标候选方案
├── docs/                       架构、配置参考、设计系统、需求矩阵、ADR、使用说明、验收指南
├── packaging/                  Inno Setup 安装脚本，winget 与 scoop 清单
├── schemas/                    config.json 的 JSON Schema
├── specs/                      SDD：宪章（000）与每个特性的 spec / plan / tasks
├── src/
│   ├── Gestrel.Core/           与平台无关的核心：输入状态机、识别器、规则、配置、本地化
│   ├── Gestrel.Platform.Windows/  Win32 接口：低级钩子、按键注入、窗口操作、轨迹层、托盘
│   ├── Gestrel.Actions/        动作执行：按键、窗口、媒体、外部命令
│   ├── Gestrel.Daemon/         常驻进程 Gestrel.exe（Native AOT）
│   └── Gestrel.Settings/       设置界面 Gestrel.Settings.exe（WPF）
├── tests/                      单元、集成、设置界面测试，手势语料与事件回放数据
├── tools/                      gestrel-replay（回放、语料评估、需求追溯）、离线 xUnit 替身、图标脚本
├── AGENTS.md                   全局开发约束（人类与 AI 助手通用）
└── CONTRIBUTING.md             贡献指南
```

## 开发方式

本项目采用 **规格驱动开发（Spec-Driven Development）**：每个特性先写规格（[示例](specs/001-input-capture/spec.md)），再写技术计划与任务清单，最后实现并按验收场景验证。每条需求都有自动化测试或手工验收记录，CI 用 `gestrel-replay trace` 检查需求与测试的对应关系（[需求矩阵](docs/requirements-matrix.md)）。所有约束见 [项目宪章](specs/000-constitution.md) 与 [AGENTS.md](AGENTS.md)。

## 致谢

- 灵感来自 [StrokeIt](https://www.tcbmi.com/strokeit/)。Gestrel 是独立的开源项目，与 StrokeIt 及其作者无关，不包含其任何代码。
- 识别算法参考了公开发表的 $1 Unistroke Recognizer（Wobbrock、Wilson、Li，UIST 2007）与 Protractor（Li，CHI 2010），为独立实现。
- [.NET](https://dotnet.microsoft.com/)（MIT）
- [Inno Setup](https://jrsoftware.org/isinfo.php)（Inno Setup License），简体中文安装界面翻译由 Zhenghan Yang 维护

完整的第三方声明见 [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md)，隐私说明见 [PRIVACY.md](PRIVACY.md)。

## 许可证

[MIT](LICENSE)
