# 配置参考（config.json v1）

位置：`%AppData%\Gestrel\config.json`（`--dev` 模式下为 `%AppData%\Gestrel-dev`）。机器可读规范见 [schemas/config.v1.schema.json](../schemas/config.v1.schema.json)。编辑器（VS Code 等）会按文件里的 `$schema` 补全和校验。

保存即生效。如果文件有错，Gestrel 继续使用上一份有效配置，并在通知中给出行号。每次由 Gestrel 写入前，都会在 `backups\` 中保留最近 10 份。

## 顶层

```jsonc
{
  "$schema": "…/config.v1.schema.json",
  "version": 1,
  "settings": { … },
  "gestures": [ { "name": "Up", "samples": [[x0,y0,x1,y1,…], …] } ],
  "global":   { "gestures": [ … ], "hotkeys": [ … ] },
  "apps":     [ … ]
}
```

## settings

| 键 | 默认 | 说明 |
| --- | --- | --- |
| `trigger.button` | `right` | `right` / `middle` / `x1` / `x2` |
| `trigger.modifiers` | `[]` | 需要同时按住的 `ctrl` / `alt` / `shift` / `win` |
| `moveThresholdDip` | 12 | 进入绘制的位移（DIP） |
| `holdTimeoutMs` | 500 | 静止超过此时长再移动，视为原生拖拽 |
| `trail.enabled` / `color` / `width` | true / `#2E9BD6` / 3 | 轨迹显示 |
| `hints.enabled` | true | 绘制时实时提示 |
| `recognition.minScore` | 0.88 | 越高越严格（误触发更少，拒识更多） |
| `recognition.rotationToleranceDegrees` | 20 | 允许的手势倾斜 |
| `disableInFullscreen` | true | 全屏程序中不拦截 |
| `hotkeysEnabled` | true | 关闭后不安装键盘钩子 |
| `pauseHotkey` | `Ctrl+Alt+Shift+G` | 暂停/恢复，`null` 表示不设 |
| `language` | `auto` | `auto` / `zh-CN` / `en` |
| `startWithWindows` | true | 开机自启（当前用户） |
| `startElevated` | false | 以管理员身份启动（由设置程序创建计划任务） |
| `notifyUnrecognized` | true | 未识别时通知 |

## 绑定与程序组

```jsonc
"apps": [
  {
    "name": "Browsers",
    "match": { "process": "chrome.exe|msedge.exe" },  // process / path / windowClass / titleRegex，全部满足才匹配
    "inheritGlobal": true,                             // false：只用本组手势和热键
    "disabled": false,                                 // true：在此程序中完全不拦截
    "gestures": [ { "gesture": "Down-Right", "actions": [ { "type": "keys", "keys": "Ctrl+W" } ] } ],
    "hotkeys":  [ { "keys": "Ctrl+Alt+T", "actions": [ { "type": "run", "target": "wt.exe" } ] } ]
  }
]
```

程序组按顺序匹配，取第一个命中的组。手势的目标是起笔处光标下的窗口，热键的目标是前台窗口。

## 动作

| type | 字段 | 说明 |
| --- | --- | --- |
| `keys` | `keys` | `Ctrl+W`；多个组合用空格分隔，如 `Ctrl+K Ctrl+C` |
| `window` | `op` | `minimize` `maximize` `restore` `toggleMaximize` `close` `moveToNextMonitor` `toggleTopmost` `activate` |
| `run` | `target`, `arguments`, `workingDirectory` | 通过外壳打开程序、文件或 URL |
| `text` | `text` | 输入 Unicode 文本 |
| `scroll` | `direction`, `amount` | 滚轮格数 |
| `click` | `button`, `at` (`start`/`current`), `double` | 合成点击 |
| `media` | `key` | `playPause` `next` `previous` `stop` `volumeUp` `volumeDown` `mute` |
| `delay` | `ms` | 0–60000 |
| `command` | `command`, `arguments`, `workingDirectory`, `timeoutMs`, `wait`, `hidden` | 外部程序，见下 |

一个绑定的多个动作按顺序执行，任一步失败即中止。

### 外部命令的环境变量（FR-32）

`GESTREL_SOURCE`（gesture/hotkey）、`GESTREL_GESTURE`、`GESTREL_HWND`、`GESTREL_PID`、`GESTREL_EXE`、`GESTREL_PROCESS`、`GESTREL_TITLE`、`GESTREL_CLASS`、`GESTREL_START_X/Y`、`GESTREL_END_X/Y`。超过 `timeoutMs`（默认 10 秒）后，会结束整个进程树。外部命令永远不会被自动提权。

导入含 `command` 或 `run` 的配置时，设置程序会先列出全部命令行，用户确认后才写入（FR-33）。
