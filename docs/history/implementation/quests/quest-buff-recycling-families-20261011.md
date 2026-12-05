# 任务 Buff 原子回收公共能力（2026-10-11）

本批接入 `CheckBuff ... recycle=1` 的完整交付消费者，按效果能力处理整类数据。
没有任务/物品 ID 成功白名单。本人道具触发场景事件仍依赖施用、移速及完整事件生产者，
先完成已有公共效果 Runtime 的回收链，避免奖励先成功但效果或属性留在场景。

## 依据与候选范围

当前 Impact `18.0.1.58`：game.bin SHA-256
`21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`；资源索引
`0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388`。
C_Mission V3/30 SHA-256 `47c1e0726f7f0eabf9c2e0d33d10ada3a607edb650de24d7c6116191cf3696a0`；
C_Enchant V3/63 `a3573239eb099f00801f26212613ad35fc53e0eae695b09fc05a11cfed5bffb4`。
全部定义和原始 ID 通过规范 SQLite 的现有 Catalog 读取，无新语义字段或迁移。

V15 MissionServer SHA-256
`b0b92656a1089390b16cdf9e8019b8ee84100ff9ec47b6044cb392804d211a4b`，MCP 13339 本批检查与身份核对通过：

- `MC_FinishCheckBuff2 0x5563D0` / `GenCheckBuffMission 0x444420` 注册比较目标及回收标志。
- `RemoveFinishItem 0x4733A0`，`0x473570..0x473661` 遍历 FinishCheckBuffs，
  回收标志非零时生成 `remove_enchant <effect_id> 0`，与物品回收共同交给 Zone 过渡命令。

V15 ZoneServer SHA-256
`363784bd678708bfb54c767b7a2eb33e4313e0bb18a4bc28cebec051224bd42f`，MCP 13338 本批检查与身份核对通过：

- `TC_RemoveEnchant 0x91FE00`，第二参数 0 选择本人，`0x91FF68` 调用 `ILifeEntity::RemoveEnchantByID(id,0,0,0,0)`。
- `ILifeEntity::RemoveEnchantByID 0xA3DF00`，无施用者/等级选择时按 ID 找出匹配实例并逐一移除，触发清理和更新。

由此采用“回收指定效果 ID 的本人实例”，不将目标数量误作扣层数量。
V15 分服务命令链不能证明 SQLite 原子性；以下场景锁、单次授权和 SQLite 回滚属于本地事务策略。
原始 MCP 结果保存 `work/exports/18.0.1.58_21b311448cd9/quest-buff-recycling-20261011/`，
`RemoveFinishItem` 与 Zone 两函数均返回完整反编译，非截断结果。

## 实现与原子边界

公共进度入口 `TryCommitPlayerWeaponAttributes` / `TryCommitPlayerHealth` 增加可选效果回收集合，默认路径保持既有行为。
场景锁内先推进到期、确认当前 lease、数量完整性、实例归属、控制基线、属性批次和 Buff 发布提案，
使用既有 `CandidateCombatEffectRuntime.PrepareRemoval` 与 `TryCommitCombatEffects`，不另建效果清理器。

`SceneBuffRemovalCommit` 是该同步持久化回调内的单次能力，绑定角色、lease、效果 ID 集合和线程，
离开回调即失效；不同角色、不同集合、旧对象及重复使用拒绝。
`NativeQuestStore` 在同一 SQLite 奖励事务内读取目标事实，处理回收标记时校验此能力，再执行公共库存/货币奖励。
标记不是 SQL 空操作：实际移除由外层已预检的场景提案提交，直接调用 Store 没有场景能力不能交付回收目标。
重复目标槽位共享同一效果时，按不同 ID 集合回收一次。

持久化成功后，提案一次性更新真实实例、数量、控制、属性贡献及公共 Buff 通知，随后更新进度/HP快照。
奖励、库存满包或提交前 Profile 验证失败会抛出并回滚 SQLite，提案未提交，原有 Buff 完整保留。
调用者必须在 SQLite 提交前完成身份/能力/Profile验证，拒绝计划必须抛出以取消场景提案；
**提交后抛出、回调内再次提交另一事务或重入场景/网络不是支持的调用契约**。

仅支持公共 Runtime 真正拥有的完整实例。外部持久恢复、Fury 等其他来源不因图标存在就放行，
持有数量与 Runtime 实例不一致、未知来源或不完整数量明确拒绝。
已知缺失效果是数量 0，<=0 等有效目标可以完成一个空回收提案；未知数量不能当作 0。

宿主领取/刷新/交付沿用四比较及权威快照。交付通过通用进度入口传入整组 ID，
提交后立即刷新公共场景出口，发布原生 Buff 删除；发送失败不会重新执行已提交的奖励事务。

## 同类扫描

继续用生产 `NativeQuestStore.Check` 只读检查全部 3391 当前定义：

| 指标 | 上批观察能力 | 本批回收能力 |
| --- | ---: | ---: |
| 完整任务静态通过 | 1183 | 1260 |
| 完整任务有缺口 | 2208 | 2131 |
| CheckBuff目标全部通过的任务 | 26 | 370 |
| 上述任务中完整静态通过 | 7 | 84 |
| CheckBuff槽位诊断 | 755 | 323 |

650 个同类任务均已检查；本批新增 344 个目标资格、77 个完整静态资格。
其余 280 个 CheckBuff 任务仍有参数或生产者缺口，其他阶段有缺口的任务也不放行。
这些是静态预检计数，不能宣布 1260 条完整生命周期或当前全部道具生产链已实机验收。
报告 `capabilities-recycling.json` 是诊断产物，不是运行静态资料的副本。
当前 3237 的 45134/2051 与 30300/45138/1076、施用和 S002 event1 完整生产链继续待补，详见
[上批生产者台账](quest-buff-observer-families-20261011.md)。

## 验证、共享改动与运行

- 新增回收定向：满包后的奖励/任务/效果回滚、重复目标、错误 ID 集合、跨角色能力、提交前 Profile 验证失败、
  旧能力重放、已知缺失、控制及属性贡献移除、多个效果一次提交、到期后拒绝旧 Ready。
- 新增隔离 TCP：权威 Buff 添加 → tick Ready → 原生 NPC 交付 → 金币与公共 Buff 删除 → 重复窗口拒绝 → 重登不恢复。
  明确替换隔离 fixture 的任务脚本，**不将其标为当前3227原始任务验证**。
- `server:quest-families:check` 11 组任务及直接链路检查通过，保留原始3238→3239 TCP验证。
  场景健康/玩家技能、Buff 属性、复活、Fury 共5组直接受影响模块定向验证通过，编译0警告/0错误。
- 修改的 8 个服务端文件复用检查通过，无字段确认批次，不运行全量测试或全量 check。
- 本批涉及共享健康/Fury及 Zone 进度入口的功能区域；保留怪物技能、出生工厂和资源入库等其他模块有效在途改动。
  编译过程中遇到这些模块尚未完成的接口更新，等待其源码完成后编译通过，没有回退或覆盖它们。

日志 `work/logs/20261011/quest-buff-recycling-family-final.log`、`quest-buff-recycling-tcp-2.log`、
`quest-buff-recycling-scene.log`、`quest-buff-recycling-state-direct.log`、`quest-buff-recycling-reuse-final.log`。

## 当前运行核对（2026-10-11 01:24）

共享运行更新已经在01:20包含本批生产代码，故本聊天未再重复重启或迁移业务库。

- 实际 PID36992，命令行指向 `work/runtime/server/ab5248e0e52a42efa2b117956f4e1504/Impact.Server.dll`。
- 运行 DLL 与默认源码构建产物的 SHA-256 相同：
  `d2e335651208cbcf599d665d9e46d60c4ce51c9553da7c8158d2d5d7ae725fb3`。
- 反射核对运行程序集已存在本批 `SceneBuffRemovalCommit.Authorize(characterId, actual)` 的角色绑定接口，
  不能以旧版仅校验效果集合的接口充当最终产物。生产源文件最后修改早于该01:20构建。
- 6545..6548 监听均为PID36992；stderr为空；stdout `work/logs/20261011/local-server-012022-292.out.log`。
- 没有人工修改角色任务；自动验证与运行产物已登记，未把其他Buff操作日志或隔离TCP当作实际任务验收。
  当前3237的道具施用及完整效果生产者继续待补。
