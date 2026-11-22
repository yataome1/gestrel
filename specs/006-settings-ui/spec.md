# 006 设置界面 — 规范

状态：已实现（0.9.0） · 来源：《Windows 11 鼠标手势工具 SDD 规划》第 3 节

## 需求

“验证”列：`auto` 必须有带 `[Trait("Req", "<编号>")]` 的自动化测试，CI 的 `gestrel-replay trace` 会检查；`manual` 在 docs/acceptance.md 的手工验收矩阵中留记录；`auto+manual` 两者都要。

本特性不新增需求编号，实现第 3 节中与界面相关的部分：FR-12、FR-13、FR-14、FR-21、FR-22、FR-33、FR-41、FR-43、FR-52。

## 修订记录

- 2026-11-22：首版。FR-11 阈值由语料评测确定为 minScore 0.88、margin 0.02、shape 权重 0.4（见 002 plan）。
