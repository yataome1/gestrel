# 006 实现方案

## 设计

- `Gestrel.Settings.exe`（WPF，依赖框架发布）只引用 Core，编辑配置的工作副本，保存时校验并原子写入。
- 学习画布（`StrokeCanvas`）在本窗口内采集左键或右键轨迹；常驻进程识别出 `Gestrel.Settings.exe` 后放行，不把它当作手势。
- `--learn <base64>`：常驻进程把未识别的轨迹归一化后经命令行传入，不落盘。
- 动作编辑：每行“类型 + 参数 + 附加参数”，非法输入实时提示且不写回。
- 提权自启：通过 UAC 运行 `schtasks /Create ... /RL HIGHEST`。
