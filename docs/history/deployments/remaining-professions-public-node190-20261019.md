# 余下十一职业 node190：公共精确零方向接触运行更新

2026-10-19 17:07（Asia/Shanghai），总负责人完成 production190 必要增量构建 18.63 秒、0 警告/0 错误；单文件 selected reuse（含当前规范 SQLite database）PASS。随后完成公共 crash-retirement、完整构建复制和五服务启动。harness191 必要构建 24.81 秒、0 警告/0 错误，测试源码 23 项。没有执行回归或全量测试。

本报告只读核对保存的 manifest/log 和实际文件，没有另行构建、运行 native、调用 HTTP、读写 PG 或操作服务。192 的真实战斗结论另行记录，不能由编译、发布或 Ready 预写通过。

## 产品与来源边界

相对 [node180](remaining-professions-public-node180-20261019.md) 的 184 项目标源清单，本次仅追加 `CandidateLinearSkillGeometry.cs`，其余 184 项 SHA 保持一致。185 项当前目标源码逐一重算匹配 190 冻结。唯一 selected 产品文件 SHA-256 为 `B1DFB36FC603DD170CF904733082CA4E73DA84B59892974CF22D1578AC489102`。

[精确零方向修复](../../findings/remaining-linear-zero-origin-189-20261019.md) 将公共直线接触与已有选择边界对齐：通过有限数、正 width/range 和非负身体半径门后，精确零向量只允许身体覆盖原点，距离为 0；不虚构朝向、不扩成 width/range 圆、不引入误差。非零矩形、身体接触和屏障排序保持原算法。该规则仍为显式本地候选，不是官服公式确认。189 的原宠 cast 未结算失败保持失败。

实际 196 个构建文件重算匹配固定产物；196 个服务 snapshot 文件同时匹配固定构建和发布清单，47 个实际依赖 DLL 匹配记录。Archive/Game/Map 中实际 Core 均为 `AA805B2B45FF18C96C5EEC3AF96B9BD1CD6BCA232FC94EB8DAE4B036B41F731F`；Login/Gateway 不引用 Core。主 DLL 未改变并不表示 Core 更新未发布。

harness191 实际 DLL SHA-256 为 `E496F8F59017864F0356D1DD193BAA38F5582DDA4C8F9C97EDB1E5FF9BAF4A12`，实际 Core 与上述产品 pin 一致。23 项当前测试源码重算匹配冻结。新增的共享几何断言随必要测试宿主编译，未运行这些回归断言；不能把编译成功写成测试通过。

## 已退出旧身份的准确退休

`before-development-stop-190.json` 保存时，五条状态已经是 `running=false`，PID/instance 即时字段为空；历史日志路径仍在。公共 intent `6a4ce3c3-1d67-4901-a821-0dfc66912353` 保存的 OriginalState 则包含原 180 的准确 PID、ProcessStartUtcTicks、instance/deployment/build，五条均与旧发布记录吻合。intent 请求时间 `2026-10-19T17:07:54.8059361+08:00`，SHA-256 为 `5D00F4348A7295BA29EF2FBD9ABD4A468D91E31DF6FD4F41223BF89AD2AA79C7`。

本次五条 dev-stop 结果均为 `terminationRequested=false`、`processExited=true`、`drainSkipped=true`、`crashRetired=true`、`safelyStopped=false`。因此本报告记录已退出旧身份经公共入口退休，不写本次实际终止了仍活着的进程，也不把历史 OriginalDrain 当作当前正常停服证明。未伪造业务回执或清除 owner。

| 服务 | 原 180 PID / instance | 新 190 PID / instance |
| --- | --- | --- |
| Archive | 27164 / `31aa514a-81af-426e-83c1-8c6c81175fb9` | 12520 / `23ab3d68-9afb-40fc-b752-cb5f3a1f2d33` |
| Login | 22156 / `76d5b44e-4bdc-475c-8260-c26d90f82b0a` | 636 / `0a9bd365-5fe9-42c0-b264-334b5a5fb2b8` |
| Game | 9180 / `a3eeac51-5ce4-45a3-afa3-e7cdd7c946a2` | 9856 / `797f247b-b9ae-490b-b54b-bf7283bc98e2` |
| Map | 14772 / `c928100d-144a-4b9d-a18d-ce0798e7c6d3` | 25520 / `59551046-7318-44f2-9712-a9ce4537e5b2` |
| Gateway | 24228 / `84ccfa90-ccc5-4204-a845-36e5ab563684` | 15212 / `e374f2a0-8102-4362-8edb-839838e0f669` |

保存的新五服务 running/ready/authenticated 均 true，Queue Pending/UnresolvedOperations/RetainedBytes 均 0。保存的 6545–6548 四端口均 Listening，归属新 Gateway PID 15212。新 Map 日志为 `work/logs/20261019/services/map/59551046731844f29712a9ce4537e5b2/stdout.log`。这些仅是发布时状态，不是全场景稳定性验收。

## 原件与待验

原件前缀 `work/tmp/remaining-professions-`：`production190-{source-files,fixed-artifacts,build-proof}.json`、`production-build-190.log`、`before-development-stop-190.json`、`development-stop-190.log`、`published-190-{pins,copy,start,verify}.log`、`published-190-{fleet,ports,dependency-hashes,all-artifact-hashes}.json`、`harness191-{source-files,build-proof}.json` 和 `test-harness-build-191.log`。复用和定向 diff 为 `remaining-public-mechanisms-{selected,reuse,diff}-190.*`。完整独立重算结果位于 `remaining-professions-node190-deployment-derived.json`（Issues 为空）及 `remaining-professions-node190-source-boundary-derived.json`。

保留真实账号、角色、库存与进度。192 需分别检查有限 Boss 战斗通过，以及原宠首个准确 source/cast 是否真正出现 Origin==Aim 并完成对应正伤害结算；普通非零方向成功不能替代精确零方向故障复现。多消费者、原点重合屏障及其 owner/source 生命周期仍按后续集中证据分别验收。本子批未改共享四份当前文档。
