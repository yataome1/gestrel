# 配置参考（config.json v2）

位置：`%AppData%\Gestrel\config.json`（`--dev` 模式下为 `%AppData%\Gestrel-dev`）。机器可读规范见 [schemas/config.v2.schema.json](../schemas/config.v2.schema.json)。编辑器（VS Code 等）会按文件里的 `$schema` 补全和校验。

设置界面的所有改动实时自动原子写入并热加载生效；旧版 `v1` 配置会在加载时自动迁移到 `v2`。如果手动编辑的文件有错，Gestrel 继续使用上一份有效配置，并在通知中给出错误原因。

## 顶层

```jsonc
{
  "$schema": "…/config.v2.schema.json",
  "version": 2,
  "kind": "full", // 可选："full"（默认，完整配置）或 "patch"（增量规则包，不含 settings 与 disabledApps）
  "settings": { … },
  "gestures": [ { "name": "Up", "builtIn": true, "samples": [[x0,y0,x1,y1,…], …] } ],
  "global":   { "gestures": [ … ] },
  "apps":     [ … ],
  "disabledApps": [ { "target": "process", "pattern": "notepad.exe", "fuzzy": false } ]
}
```

增量规则包（`"kind": "patch"`）只包含选中的 `apps`、可选的 `global` 以及被它们引用的自定义手势 `gestures`，不包含 `settings` 与 `disabledApps`。通过设置界面的「导入配置」导入时，会自动进入合并补充模式并保留当前全局设置。

系统内置手势（`builtIn: true`，共 49 个：43 个单笔图形手势 + 6 个无图形右键组合手势 `Right+Left`、`Right+Middle`、`Right+X1`、`Right+X2`、`Right+WheelUp`、`Right+WheelDown`，`kind: "rocker"`）在加载和保存时会自动保障存在且不可删除，单笔手势支持追加个人样本或恢复默认样本。

## settings

| 键 | 默认 | 说明 |
| --- | --- | --- |
| `trigger.button` | `right` | `right` / `middle` / `x1` / `x2` |
| `bypassKey` | `ctrl` | 按住该键时临时禁用手势：`ctrl` / `alt` / `shift` |
| `moveThresholdDip` | 12 | 进入绘制的位移（DIP，高级项，仅 JSON 配置） |
| `holdTimeoutMs` | 500 | 静止超过此时长再移动视为原生拖拽（高级项，仅 JSON 配置） |
| `trail.enabled` / `color` / `width` | true / `#2E9BD6` / 3 | 轨迹显示 |
| `hints.enabled` | true | 绘制时实时提示 |
| `recognition.minScore` | 0.88 | 识别阈值（高级项，仅 JSON 配置） |
| `recognition.rotationToleranceDegrees` | 10 | 允许的手势倾斜角度（高级项，仅 JSON 配置） |
| `disableInFullscreen` | true | 全屏程序中自动禁用 |
| `language` | `auto` | `auto` / `zh-CN` / `en` |
| `theme` | `system` | 界面主题：`system`（跟随系统）/ `light`（浅色）/ `dark`（深色） |
| `startWithWindows` | true | 开机自启（当前用户） |
| `startElevated` | false | 以管理员身份启动（由设置程序创建计划任务） |
| `notifyUnrecognized` | false | 未识别时弹出系统通知 |

## 程序组与禁用列表

```jsonc
"apps": [
  {
    "name": "Browsers",
    "match": {
      "process": "chrome.exe|msedge.exe", // process / path / windowClass / title / titleRegex，全部满足才匹配
      "fuzzy": false                      // true：启用通配符子串匹配 (*, ?, [abc], [a-z], [!abc])
    },
    "inheritGlobal": true,                // false：只用本组手势
    "gestures": [ { "gesture": "Down-Right", "actions": [ { "type": "keys", "keys": "Ctrl+W" } ] } ]
  }
],
"disabledApps": [
  { "target": "windowTitle", "pattern": "not*p[ao]d", "fuzzy": true }
]
```

- `disabledApps` 优先判定：命中任一条规则时，Gestrel 直接放行所有鼠标事件。`target` 支持 `process`（程序名字）、`windowClass`（窗口类）、`windowTitle`（窗口标题）。
- `fuzzy: true` 时支持不区分大小写的通配符子串匹配（`*`、`?`、`[abc]`、`[a-z]`、`[!abc]`），例如 `not*p[ao]d` 可匹配 `"my notepad"`、`"the notXpod"`、`"notepad"`。
- `apps` 按顺序匹配，取第一个命中的程序组；手势目标为起笔处光标下的顶层窗口。

## 动作

| type | 字段 | 说明 |
| --- | --- | --- |
| `keys` | `keys` | `Ctrl+W`；多段组合用空格分隔（`Ctrl+K Ctrl+C`）；支持鼠标按键与纵横向滚轮（`MouseLeft`/`MouseRight`/`MouseMiddle`/`MouseX1`/`MouseX2`/`WheelUp`/`WheelDown`/`WheelLeft`/`WheelRight`）及滚轮步频后缀 `*N`（1–100，如 `Ctrl+MouseLeft`、`WheelRight*5`、`Shift+WheelDown*5`） |
| `window` | `op` | `minimize` `maximize` `restore` `toggleMaximize` `close` `moveToNextMonitor` `toggleTopmost` `activate` |
| `run` | `target`, `arguments`, `workingDirectory` | 通过外壳打开程序、文件或 URL |
| `text` | `text` | 输入 Unicode 文本 |
| `scroll` | `direction`, `amount`, `modifiers` | 滚轮格数（1–100）；可选 `modifiers`（如 `["shift"]`、`["ctrl", "shift"]` 用于 Excel 横向滚动） |
| `click` | `button`, `at` (`start`/`current`), `double` | 合成单击或双击（支持 `left`/`right`/`middle`/`x1`/`x2`） |
| `media` | `key` | `playPause` `next` `previous` `stop` `volumeUp` `volumeDown` `mute` |
| `delay` | `ms` | 1–30000 毫秒 |
| `command` | `command`, `arguments`, `workingDirectory`, `timeoutMs`, `wait`, `hidden` | 外部程序，见下 |

一个绑定的多个动作按顺序执行，任一步失败即中止。

### 外部命令的环境变量（FR-32）

`GESTREL_SOURCE`（`gesture`）、`GESTREL_GESTURE`、`GESTREL_HWND`、`GESTREL_PID`、`GESTREL_EXE`、`GESTREL_PROCESS`、`GESTREL_TITLE`、`GESTREL_CLASS`、`GESTREL_START_X/Y`、`GESTREL_END_X/Y`。超过 `timeoutMs`（默认 10 秒）后，会结束整个进程树。外部命令永远不会被自动提权。

导入含 `command` 或 `run` 的配置时，设置程序会先列出全部命令行，用户确认后才写入（FR-33）。
