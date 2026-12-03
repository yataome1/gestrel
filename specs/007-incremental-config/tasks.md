# 007 增量配置分享与 v1.1.0 体验修复 — 任务清单

- [x] `T701` 落盘 `specs/007-incremental-config/{spec.md,plan.md,tasks.md}`（SDD 第一步）
- [x] `T702` 新增 `ConfigPatch` 模型、注册 AOT JSON 上下文并更新 `schemas/config.v2.schema.json` 支持 `kind: "patch"`（FR-45）
- [x] `T703` 实现 `ConfigPatchTransfer`（选择性导出、自动提取关联自定义手势、智能合并预览、冲突解决与外部命令审计）（FR-45, FR-46）
- [x] `T704` 为 `ConfigPatchTransfer` 补充 `[Trait("Req", "FR-45")]` / `[Trait("Req", "FR-46")]` 自动化单元测试
- [x] `T705` 在设置界面接入「导出此程序组」右键菜单、「导出规则包」多选弹窗（`ExportPatchWindow`）与「增量配置合并预览弹窗」（`PatchImportWindow`）（FR-45, FR-46）
- [x] `T706` 在 `Gestrel.Settings` 的 `ActionsEditor` 实现焦点作用域瞬态 `WH_KEYBOARD_LL` 录制器（`KeyRecorderHook`），支持直接录制 `Win + Key` 并抑制开始菜单/系统热键（FR-47）
- [x] `T707` 统一关于页 Slogan 与 `README` / 用户指南 / 设计系统文档中的 `Windows 11` → `Windows`，补充 `[Trait("Req", "FR-48")]` 静态检查测试（FR-48）
- [x] `T708` 补充 `SettingsSmokeTests` 覆盖新弹窗，更新配置参考文档，通过全量 CI（`format` / `build` / `tests` / `eval` / `trace` / `aot`）
