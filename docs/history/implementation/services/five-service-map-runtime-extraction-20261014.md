# 五服务 S5：Map 场景运行与实际共同提交入口

日期：2026-10-14。依据当前[五服务方案](../../snapshots/20261016/project/multi-service-deployment-plan-20261014.md)。本记录描述本批源码边界；未运行模块测试、协议模拟、故障注入、数据库操作、服务切换或实机验证。本批集成入口统一执行的生产工程必要增量编译已通过，0 warning、0 error，日志 `work/tmp/five-service-map-s5/build.log`；不能由编译或源码接线推定运行验收。

## 唯一源码与职责

场景定义、共享场景创建、逐场景 Tick 调度、技能执行适配以及四份 `ZoneSceneRuntime` partial、Buff/属性/库存/通知发布器从 Game 物理提入 `Shared/Impact.Gameplay.Core/Scenes`，保持原 namespace。`SceneDefinitionFactory` 是共享场景定义的唯一创建算法；旧薄组合调用同一实现。装备计算抽成 `PlayerCombatEquipmentProjection`，原 Store 转调这一纯计算入口，没有向 Map 复制角色 Store 或资产协调器。

`Services/Impact.Map` 组合真实 Map 运行。它引用 Core、公共服务契约及 World.Operations，不引用 Game 应用；业务 PG、连接池和资产提交仍由 Game/Archive 负责。Core 仍保留既有 PG/SQLite 兼容原语，因此这里只确认 Map 业务接线没有构造 PG Store，不能据此称共享库的存储源码已物理纯化。

本批移动证据在忽略目录 `work/tmp/map-source-moves.json`、`map-presentation-moves.json`、`map-world-factory-extract.json`；当前源码清单与 hash 在 `work/tmp/map-runtime-source-manifest.json`。初次搬移记录与后续修改 hash 分开，不能用后续修改 hash 宣称内容始终未变。

## 实际链路

| 入口 | 实际行为 |
| --- | --- |
| 入场 | Game 提供冻结角色、装备、属性来源、原 Gateway 连接、初始化包和资料 hash；Map 预约实际 scene epoch、lease 与 incarnation。共同提案的实际初始 Location 保存产生新资产版本时，Map 固定最终 view 并在 Apply 安装真实 revision，原 seed hash 不变；共同完成且双方确认后才激活。初始化期间只暂停本角色，15433 完成后启动原 AOI 视图。 |
| 纯实时 | 原资源驱动移动、跳跃、普攻、目标/中心技能、职业资源、技能时间线、AI、逐场景 Tick、原 biology AOI 及采集在 Map 运行；不等待 PG。 |
| 真实成本 | cast item、实际武器耐久、拾取与就近复活使用固定 `MapAssetCostRequest`。Map 保留真实角色/目标/effect 预约，Game 规划资产结果，共同 Decision/Finalize/确认后发布。真实场景 gate 不跨 IPC 等待。 |
| 攻击触发 | Fury 概率、目标、护盾与 HP cut 在纯准备阶段固定，效果、伤害及触发冷却只在实际安装阶段提交。触发先杀死主目标时按成功的 effect-only action 结束，不创建基础普攻或扣耐久。cast preflight 停在资源回调之前，未提交 Fury、技能冷却或效果。 |
| 死亡与掉落 | 自然事件在 HP cut 前预约有界容量，掉落 RNG 固定一次。死亡原 source ID/scene sequence 保留，owner sequence 独立。来自 Map 预约动作的死亡源到实际 Release 才开放，不能在另一角色的成本共同完成前发奖励；同 owner 的后续事件也不能越过这一待开放前缀。死亡任务资格使用真实奖励归属人的冻结 Enchant；缺失资料保留 Unknown。Game 沿同 source 规划经验、任务、库存和溢出地面物，Map 安装同结果。 |
| 输出 | Map 是 Zone 唯一 writer。共同完成后的 Inventory/任务/属性固定包组先进入原 Map 输出队列，再释放真实预约；本地接纳包组不等待网络 ACK。HP/Actor/Buff/覆盖属性与地面结果在预约释放前保留外部可见的 before image。 |
| 复活 | 9356/4 按当前资源库 safe point 和准确 dead sequence 准备；Map Finalize 复用 `TryRevivePlayer`，恢复 1HP、清理战斗 Buff/动作/仇恨。Game 的长期 recovery/location/任务 Buff 结果异步保存，在线 HP 保持 Map 权威。 |
| 退休 | 停本角色 observer/维护任务，冻结旧 lease 的输入、AI 目标、职业/effect clocks 与召唤推进，捕获稳定的本 owner 自然前缀。已接纳自然结果完成后才在一个本地 turn 捕获最终 HP/位置/持久效果并 detach；绝对效果到期时间不因重登延长。Game 的真实最终保存 Committed 前缀确认后才清理终态共同操作。 |

共同 Commit 之后的异常保留原操作及真实预约，不把未知结果改成 Abort。Game 明确拒绝准入或共同唯一 Abort 才释放；自然预约拒绝携带“此次是否实际创建本地预约”的确定状态，不能仅因字典里查不到操作就伪造 Abort。成本使用 actor 内递增 `OwnerCostSequence`，已归档终态可压缩为前缀，旧请求不能因为缓存清理重新消费。

Map 离场策略：撤销离场角色对尚活 biology 的未结算首次归属，后续真实伤害重新确立归属；不改其他角色、已死亡事件或已经预约的死亡归属。这是本项目本批明确的离场策略，尚未由 Impact 实机证实。若 B 已预约了对 A 首次归属怪物的致死 cut，A 退休在 gate 外等这一真实关联动作完成，再固定自己的自然事件前缀；不能把尚未完成的关联死亡误判为无关 B，或覆盖其原奖励归属。

首伤归属 A、真实终击 B 是合法的多人来源。普通经验/掉落仍走 A 的原事件；Map 对 B 追加稳定、独立 owner sequence 的 `TaskOnly` 子事件，携带 B 的准确 killer lease/Enchant，复用公共击杀任务算法，避免把 B 的任务进度丢掉或把普通奖励重复给 B。两份来源共享原死亡与真实动作 Release 门控，按双 recipient 预留容量。任务物品缓存只固定 prototype/RNG；库存规划清除 prototype ID 后沿角色的真实 ID 预约分配，不把未消费的旧 prototype 当作已接受物品 ID。

effect proposal 沿原 `CandidateEffectCommitReservation` 合并无关 owner 的变化，固定 RNG/盾损不重抽；装备/攻击宏队列按原事件轮转，预约中的实际参与者延后，其他角色仍推进。退休只停止离场 caster 的周期命令，受方的其他效果及绝对到期仍推进，避免退场 A 的 effect 让 B 整套 clock 永久停住。

本次静态收口发现并去掉技能受理阶段的过宽预约：敌方 AOE 的未来范围不再预约附近玩家或未来可能受击的 biology。接受/扣成本阶段保留 source、准确 primary，以及 `TryBegin` 立即应用忍者伙伴效果的真实自有 pet；mode3 玩家名单只复用公共 team 目标算法。之后的纯 Map impact 仍按原时序与实际目标推进。敌方 AOE 带 cast item 等待时，无关 B 移动/技能不应被预约，这是集中测试项。

## 待集中测试与剩余边界

- 百人、多场景并发与同场景不同角色：慢资产/网络/未知共同结果只挡实际冲突参与者；对同一怪物的两次伤害属于真实依赖。
- 普攻 Fury 四档、概率失败、护盾吸收、触发杀死主目标、耐久归零、cast item 拒绝及任一 RPC 回执丢失；确认拒绝前没有 HP/Buff/冷却半结果。
- 技能准备、第一次 impact 耐久、保持/范围/链式技能、召唤、采集及活跃持久 Buff 的离线时间扣减；准备/退休后的旧 lease 不再生成自然事件。
- 地面生成/容量/过期/拾取距离与归属、相同 claim 重放及库存溢出；掉落、经验、任务 RNG 不在重试中重抽。首伤 A/终击 B 分别获得普通奖励与正确任务进度，双来源容量与同 owner 缺前缀不越序。
- 输出 accepted input prefix、共同 proof、RC4 单 writer、发送失败后保留业务完成、observer 停止后的准确最后输出前缀。
- 死亡立即点击就近复活、临时 MaxHP Buff、Fury 死亡清理、复活 1HP 与持久 Buff 清理，以及退休 final save 的 HP/位置/绝对到期。
- 本批迁的是已有场景能力。原 AOI 发布器的 biology 视图不等于新增了完整其他玩家 appearance 广播；菜单回选人源码已沿准确 Map 退休接线，待集中测试。角色永久业务输入、聊天/GM、道具持续恢复与跨图等整类边界需分别沿 Game/Map 公共值协议接线，不能用“Map 有 handler”宣称所有 native 消息迁完。
- 首次静态资料资格仍需集中观察，预热与真实运行缺口分开记录；编译或移除同名文件不证明 SQLite 首次读取延迟已消失。

本批没有部署；现运行二进制不能据此宣称已切为 Map 分进程。
