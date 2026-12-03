<p align="center"><img src="assets/gestrel-256.png" width="96" alt="Gestrel"></p>

<h1 align="center">Gestrel</h1>

<p align="center">轻量、纯粹的鼠标手势工具 · Windows</p>

<p align="center">
  <a href="https://github.com/yataome1/gestrel/actions/workflows/ci.yml"><img src="https://github.com/yataome1/gestrel/actions/workflows/ci.yml/badge.svg" alt="CI"></a>
  <a href="LICENSE"><img src="https://img.shields.io/badge/license-MIT-blue.svg" alt="MIT"></a>
</p>

<p align="center">简体中文 | <a href="README.en.md">English</a></p>

Gestrel 是一款面向 Windows 的鼠标手势工具。按住右键随手画一笔，即可完成窗口控制、标签切换、翻页、调节音量等操作——内置开箱即用的常用手势，更支持自由创建手势、按程序定制规则与编排多步动作，按需无限扩展。

## 核心特点

- **自由定制，无限扩展**：内置 49 个常用手势开箱即用；支持通过「学习模式」自由绘制并创建**自定义手势**、为**任意程序**配置专属规则（同手势在不同软件执行不同动作），并为每条手势编排单步或**多步动作链**（快捷键含 `Win+Key` 直录、窗口操作、滚动、点击、媒体控制、启动程序/脚本、输入文字等）——理论上可按需配置无限组合。
- **不打扰日常操作**：右键单击照常弹出菜单；按住静止半秒再拖仍为原生右键拖拽；按住 `Ctrl` 临时绕过；全屏游戏/视频自动暂停；单击托盘图标随时暂停或恢复，也可将特定程序加入禁用名单。
- **组合手势与学习模式**：支持「按住右键 + 侧键/左键/中键/滚轮」免画图连续触发（适合翻页与表格横滚）；学习模式提供动画演示练习、冲突提醒与三笔录入新手势。
- **配置便携与增量分享**：修改即时生效并支持撤销；除完整备份与 StrokeIt `.cfg` 导入外，支持按程序组导出**增量规则包**分享给他人，导入时智能合并且保留原有设置；免安装版随文件夹即走。
- **轻量、纯粹、完全离线**：安装包仅数 MB，后台常驻极低占用，关闭设置窗口即释放内存；**不联网、无遥测、无账号**，轨迹仅在主动保存为手势时写入本机。
- **原生 Windows 体验**：多显示器不同缩放比例精准跟随；支持 x64 与 ARM64；跟随系统浅色/深色模式与三套主题配色；简体中文与英文界面。

## 上手指南

### 1. 安装

从 [Releases](https://github.com/yataome1/gestrel/releases) 下载对应版本：

| 文件 | 说明 |
|---|---|
| `Gestrel-x.y.z-win-x64-setup.exe` | 安装版（无需管理员权限，可选开机自启） |
| `Gestrel-x.y.z-win-x64-portable.zip` | 免安装版，解压运行 `Gestrel.exe`，配置存于同目录 |
| `Gestrel-x.y.z-win-arm64-setup.exe` / `-portable.zip` | ARM64 设备（如部分 Surface、Copilot+ PC） |

系统要求：Windows 10 及以上。设置界面需要 [.NET 10 桌面运行时](https://dotnet.microsoft.com/download/dotnet/10.0)（安装版会自动提示下载；后台手势本身不依赖它）。

> 安装包暂未代码签名，首次运行若遇 SmartScreen 提示，点「更多信息 → 仍要运行」即可。校验完整性见 [核对下载的文件](#核对下载的文件)。

### 2. 默认常用手势

启动后任务栏右下角会出现折纸红隼图标。按住右键画一笔即可触发（箭头按笔画顺序书写）：

| 手势 | 所有程序 | 浏览器 / 资源管理器 |
|---|---|---|
| ← / → | 后退 / 前进 | 同左 |
| ↑ / ↓ | 向上翻页 / 向下翻页 | 同左 |
| ↓→ | 关闭窗口 | 关闭标签页 |
| ↗（`/ Up`）/ ↙（`/ Down`） | 最大化或还原 / 去到底部 | 同左 |
| ↑↓ | 刷新 | 同左 |
| →↓ / →↑ | 窗口最小化 / 置顶或取消置顶 | 浏览器中 →↑ 为新建标签页 |
| ↑→ / ↑← / ←↑ | — | 浏览器切标签与恢复关闭页；资源管理器 ←↑ 回上级目录 |
| 顺时针 / 逆时针画圈 | 音量增大 / 减小 | 同左 |
| 右键 + 左键 / 滚轮 | 回到顶部（`Ctrl+Home`） | Excel 中右键 + 滚轮横向滚动 3 列 |

### 3. 常用操作与自定义

| 想做的事 | 操作方式 |
|---|---|
| 取消当前绘制 | 按 `Esc` 或单击左键 |
| 临时绕过 / 原生右键拖拽 | 按住 `Ctrl` 再按右键；或按住右键静止半秒后再拖 |
| 暂停 / 恢复、打开设置 | 左键单击托盘图标暂停/恢复；右键打开设置或学习模式 |
| 定制手势、程序与动作 | 设置 →「程序与动作」中编辑动作、拖靶心添加程序或禁用程序；在「学习模式」中画三笔创建新手势 |

更完整的配置说明见 [使用说明](docs/user-guide/README.zh-CN.md)。

## 核对下载的文件

将对应架构的 `SHA256SUMS-win-<架构>.txt` 与安装包放在同一目录，在 PowerShell 中执行：

```powershell
Select-String (Get-FileHash .\Gestrel-x.y.z-win-x64-setup.exe).Hash .\SHA256SUMS-win-x64.txt
```

输出匹配文件名即表示文件完好，无输出请重新下载。

## 常见问题

- **任务管理器等管理员窗口里手势无效？** 受 Windows 权限隔离限制，可在设置 →「常规」中开启「以管理员身份运行」。
- **玩游戏会误触发吗？** 全屏应用默认自动暂停；窗口化游戏可拖靶心加入「禁用的程序」。
- **如何卸载？** 在 Windows「设置 → 应用」中卸载，自启项自动清除，个人配置文件会保留。

## 参与开发

欢迎在 [Issues](https://github.com/yataome1/gestrel/issues) 反馈问题与建议。源码构建与贡献规范见 [CONTRIBUTING.md](CONTRIBUTING.md) 与 [AGENTS.md](AGENTS.md)。

## 致谢

- [leoshone](https://github.com/leoshone)（我最好的初代同事）
- 金宝（我的小太阳，首席士气官）
- 灵感来自 [StrokeIt](https://www.tcbmi.com/strokeit/)（Gestrel 为独立设计与实现的开源项目，与之无关联）。
- 基于 [.NET](https://dotnet.microsoft.com/) 构建，安装包由 [Inno Setup](https://jrsoftware.org/isinfo.php) 制作。

第三方声明见 [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md)，隐私说明见 [PRIVACY.md](PRIVACY.md)。

## 许可证

[MIT](LICENSE)
