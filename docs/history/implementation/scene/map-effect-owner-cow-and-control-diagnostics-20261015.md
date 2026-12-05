# Effect owner 写时复制与控制提案诊断（2026-10-15）

## 当前结论

现代 Map 的 effect execution 保留完整 owner 图的身份、Known/Control 基线及 revision CAS，仅把 owner 容器的深复制收口到本次可能写入的参与者。未参与的 owner 继续共享已经发布的只读值。此批源码冻结于 `2026-10-15T12:51:00.0639144Z`，清单与 SHA-256 留在 `work/tmp/five-service-mixed-combat-20261015/effect-owner-cow-freeze.json`。尚未构建或运行新增断言，由本轮集中验证统一执行。

本轮百人 v4 比 v3 避免了全连接断线风暴，但仍有秒级完成排队：v4 起手 n=99，p95 1481.5ms；伤害/HP n=92，p95 5166.7ms，后者属于不完整成功样本，不能当作百人完整结果。唯一未完成技能为角色 2355 的 cast140，日志在 `2026-10-15T12:35:23.4458909Z` 记录 `skill-effect-control-owner-state-mismatch`。旧构建没有输出失败 owner，因此不能反推其具体 owner 或断言历史根因已经证实。

## 公共边界

- `Work` 仍保存完整 owner 索引和独立原始索引，`Write(entity)` 在本 Work 第一次写时深复制该 owner。递归 Once/End、血能、仇恨、驱散、浮空移除、召唤替换、护盾、职业资源和 Clock 都通过这一写入口；同一个 Work 后续写复用同一 detached owner，保留阶段内引用一致性。
- `Apply` 保守捕获 caster 与 target，因为递归命令可能把原本只读的施法者变为写入者。其他 owner 不为此深复制。原阶段属性缓存失效点、随机数决策和失败回滚保持原顺序。
- `UpdateKnownExternal`、`UpdateExternalControls` 由修改已发布对象改为复制、验证、替换，旧 Work 的 Originals 因而不会被后续外部状态更新原地修改。
- Prepared shield 子提案共享未变 owner，但独立复制父 Work 已写的 owner；父子任意一支提交或失败均不修改另一支。原全图 revision CAS 仍拒绝陈旧分支。
- Storage rebase 先对完整参与者 Original/live 值做原验证，再以当前全图为基线覆盖已固定的变更 owner；覆盖对象独立复制，保留无关角色等待期间的新状态。不重新抽签，不清除未知完成，不缩小归属或原子提交范围。
- 已发布同对象在 `SameOwner` 中以引用恒等直接证明相等；复制过的对象仍逐项核对原有完整字段。精确恒等不替代场景的实际 owner/Known/Control 校验。
- 单 owner Clock 只枚举选定实体，先复制再观察单调时间及处理到期；legacy on-demand 全 owner 时间推进继续保留，未因无 due 而跳过时间观察。

复杂度边界：若场景有 N 个 effect owner、单次操作涉及 K 个 owner，owner 容器深复制从整图容器总量降为 K 个参与 owner 的容器总量。完整索引、基线/提案 Known 与 Control 以及全图 CAS 仍按 N 处理，不能把整次执行宣称为 O(K)。此批不引入完整运行时持久结构或局部 CAS。

## 拒绝诊断与退休

控制验证保持 fail-closed，增加失败阶段和实际 actor/incarnation：scene-binding、owner-binding、Known 基线首个差异、external-control 基线、control transition/completeness/final。共同技能错误和公共 self-effect 拒绝记录保留这些细节，不记录凭据或完整请求。

源码确认一个同类退休缺口：scheduled frame 先推进 effect runtime，后删除本帧到期 biology；若 biology 删除后没有立即删除其 effect owner，同帧后续完整提案可能因退役 owner 的绑定而拒绝，下一帧才恢复。biology 模块已统一普通清理、generator clear、activity close 的精确 incarnation 清理，并补同帧复现；参见其本轮实现记录。该源码缺口与可构造复现应和 v4 未知具体 owner 的历史失败分开。

## 验证边界

总负责人后续在最终冻结源码统一构建后，`focused-owner-cow-final-report.json` 八组通过，随后 `focused-float-reason-report.json` 三组通过；新增 published 缓存最终在 `focused-published-cache-report.json` 五组通过。包含原完整 CAS、阶段、跨 owner、失败回滚、父子与 rebase 断言。生产方案必要编译和修改文件复用检查均通过；各批实际百人证据及未完成矩阵见[集中测试记录](../../validation/five-service-mixed-combat-concentrated-test-20261015.md)，不得将下文模块交付时的“未运行”当作最终验证状态。

仅完成修改文件的 `git diff --check`，无编译、测试、压测、部署、服务或数据库操作。新增断言登记在既有聚焦组：

`Effect executor owner-scoped publication, staged lazy attributes and exact registration`

待集中验证：两个 detached proposal 及 live 图隔离；后置失败不泄漏；护盾父子分支；单 owner 时钟与逆时拒绝；异步保存等待期间 B 提交后 A 重放保留 B 新状态及防重；外部 Known/Control 更新不修改已捕获对象；A 的 End 跨 owner 修改 B 时的整体提交与回滚。原阶段属性、最后一个 effect 删除、空注册证明和工厂失败断言继续执行。实际百人起手、伤害和 GC 长尾必须用统一构建的后续完整负载实测。
