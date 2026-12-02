## 关联

- 规格：`specs/NNN-name/`（琐碎修改请说明为何无需规格）
- 任务 / 需求：Txxx, FR-xx
- Issue：

## 变更说明

## 检查清单

- [ ] 遵守 [宪章](../specs/000-constitution.md) 与 [AGENTS.md](../AGENTS.md)
- [ ] spec / plan / tasks 与代码一致，行为变更已先改规格
- [ ] 涉及的每条需求都有带 `[Trait("Req", "…")]` 的测试
- [ ] `dotnet format --verify-no-changes`、`dotnet build` 与各测试项目通过
- [ ] 钩子路径仍然零分配（`InputStateMachine.Process` 中没有新增分配）
- [ ] 用户可见文本同时提供简体中文与英文；设置界面遵守 [设计系统](../docs/design-system.md)
- [ ] 已按 [docs/acceptance.md](../docs/acceptance.md) 手动验证受影响的场景
- [ ] 用户可见变更已写入 `CHANGELOG.md` 的 Unreleased；改了 `README.md` 时已同步 `README.en.md`
- [ ] 所有提交带 `Signed-off-by`，同意 [DCO 1.1](https://developercertificate.org/)
- [ ] 未包含来源不明或许可不兼容的代码与素材；新增第三方内容已注明来源和许可
