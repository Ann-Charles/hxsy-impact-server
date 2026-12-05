# 五服务 S5：Map 场景与共同提交迁入

本记录对应 2026-10-14 用户授权：先接 Game/Map 共同提交、归属和退休恢复，再迁 Tick、AI、战斗、AOI、掉落；只做必要生产编译及修改文件检查，不部署。现行约束仍以[五服务方案](../../snapshots/20261016/project/multi-service-deployment-plan-20261014.md)为准。本批没有修改运行配置、启停服务、迁移开发数据或运行测试。

## 权威和工程边界

- `Impact.Game` 是角色资产和共同决定的唯一写者；使用现有角色调度、内存提案、版本、ID 预留、防重和异步 Archive 保存。
- `Impact.Map` 实际组合当前资源 Catalog、场景注册表、独立场景 Tick、AI、战斗、AOI、HP/位置、场景动作预约和地面物来源；应用没有业务 PG target、连接池、Store 或本地存储回退。
- `Impact.World.Operations` 仅包含有界的共同操作/参与者/退休账本，依赖纯服务契约，不持有数据库、业务 callback 或实时世界。
- 场景公共算法及纯场景构造/发布器移入 Core 的 `Scenes/`，保留现有 namespace/算法；Game 内旧 `SceneCompatibility` 只供明确的旧组合宿主使用。现代 Game 不构造世界、不运行场景 Tick、不接 Zone 旧入口。不并行启动两个场景写者。
- Gateway 的 Zone 首包仍通过 Game 检查原票据、World generation/selection version 和真实角色归属；共同入场完成后后续 Zone 帧直接到 Map。World 仍到 Game。Map 独占 Zone 明文输出序号，Gateway 独占 socket/RC4。

## 共同完成、保存和恢复

固定原来源、operation ID、owner epoch/token、scene epoch、actor lease/incarnation、提案 hash 与完整参与集。流程为真实预约/固定计算 → Game 唯一 Commit/Abort → 两侧 Applied → Game 唯一 Finalize → 两侧 Finalized → 收齐双方 CompletionConfirmed → 放行冲突及发布。构造 DTO、Received 或本侧完成不能替代实际双方完成。

Game 的新共同资产提案和旧 `Mutate` 共用 `FreezeMutation` / `AcceptFixedMutation`；Prepared 不改库存/货币、不消费预留 ID。Apply 只安装一次，未共同放行期间只读仍得到 Before，新的保存批次不能包含半结果，已冻结的较早批次可以继续解析。等待为本角色异步观察，不占场景锁或共享保存工作者。Map 的真实场景预约按原 source/target incarnation 保留动作资格、相关效果时钟和 Before 可见状态，不以协议 metadata 假称已经预约了场景。

严格共同契约保留原 Archive durable root，只有实际校验的 Committed 能支持 Commit；OrdinaryMemory 不得伪装严格成功。本批普通战斗成本、自然奖励和退休使用普通内存共同入口，旧高价值业务仍须按其已有严格入口核对，不据纯协议支持宣布所有严格业务跨 Map 接线已验收。

超时/断链保留原提案、决定、回执和恢复根。Commit 后不允许改 Abort；缺少原回执保持 Unknown，不能以 TTL、未查询到结果或端点不可达证明已经释放归属。明确拒绝在未执行阶段走唯一 Abort 和实际负回执，不重授业务。普通成功保存前缀从实际 Archive Committed 批次覆盖的资产序号映射，不每次 Flush；保存与 Release 证据保留实际认证回复实例和原 receipt/hash/version。

正常退休固定准确 Route generation、已接纳输入/输出前缀以及原 Map 捕获的最终 HP/位置/效果。先解析该角色的共同操作及相关自然事件，再保存最终结果，确认原 Archive Committed 和资产 writer Release，最后确认原 Map actor fence 并释放 Zone 租约。缺少任一证明保持 RecoveryRequired，不用 Game 旧 Profile 构造丢失的最终 HP，也不因为 B 的无关奖励等待堵住 A 的退休。

首次入场共同接纳准确位置与捕获时间，形成一次真实的长期位置结果并沿既有固定批次异步保存；Map在激活前安装Game的最终资产视图及序号。后续无修改操作可沿覆盖它们的实际Committed批次确认前缀，避免无存档基线时共同账本积满；不构造空成功回执，也不对每次战斗成本Flush。明确未发布入场的失败只在真实双方Abort及原Archive writer Released后清理旧owner，缓存准确负结果。

退休的已完成证明在UI通知前缓存；发送失败不能重做最终资产事务。独立保留原退休任务至实际清理完成，正常停服仍解析所有原任务。各角色关闭与退休任务分别启动，A的未知结果不阻止B开始关闭，整体正常停服须收齐全部结果。

## 复用的业务路径

- Tick、怪物 AI、普通/技能伤害、属性工厂、Buff 生命周期和 AOI 继续使用现有数据驱动场景算法，阶段顺序保持。
- 施法扣物和首次命中耐久使用两类固定资产意图，Game 复用公共扣物及装备重算，Map 复用实际场景动作预约；固定 RNG/结果不得在超时重算。
- 技能受理/扣成本阶段只预约该阶段真正涉及的source、准确primary target及一次阶段伙伴pet；敌方AOE范围不再成为预占无关玩家或未来受击怪物的理由。后续impact仍按原纯Map阶段处理，队友范围选择复用原target mode/team算法。
- 自然死亡源先预约有界事件容量，再接受真实死亡 incarnation；Game 使用同一 `MonsterRewardStore.PlanDeferred` 和原经验/入包算法，溢出地面物由 Map 安装，拾取以准确地面物 claim 参与共同操作。场景自然序号与角色相关序号分别保留。
- 首次伤害A、最终击杀B时保持原奖励归属A；B的击杀任务使用同死亡的固定TaskOnly副来源，复用原任务算法，不重复经验或掉落。共同动作产生的自然来源在真实双方确认及预约释放前不对消费者开放。
- 本批Map离场采用整类策略：撤销该角色对仍活着且没有死亡预约的怪物未结算首次归属，后续真实伤害可重新确定归属；已死亡及已预约原来源保持。该策略用于界定离场后的权威范围，属于本项目候选玩法策略，未当作Impact已确认行为。已预约的B伤害若确实影响A的奖励，是A退休需要解析的真实依赖。
- 地面真值和claim按准确scene身份分区，容量、Before视图与过期只在所属场景的短内存临界区处理，不由一个角色维护扫描整服地面物。
- 初始化使用原请求序列和 Game 冻结的角色/库存响应，Map 按原客户端阶段发出，AOI 在 ready 后开启；Map 不持有第二份资产变更权。

本批覆盖核心场景，尚未完成全部旧Zone业务的跨服务来源迁移。普通商店、换装/强化、普通道具、任务交互、chat/GM等Game业务尚未接Map到Game的typed原生转发；未接消息只记录可定位诊断，没有业务成功或回退旧Zone handler。高价值业务的严格共同接线、场景转移与实例进度存档也须逐类收口，不能将本批记作S5全部退出。附近复活及菜单回选人沿原公共规则接入，功能仍待集中验证。

## 检查和待集中测试

本批必要生产依赖图 `dotnet build Hxsy.ServiceFoundation.slnf --no-restore` 最终通过，零警告、零错误。Map准备阶段的明确资料拒绝定向修复后，增量编译 `Impact.MapHost.csproj` 及其必要依赖；最后收口公共技能受理预约范围后，再增量更新同生产图的共享算法消费者，均通过。中间编译发现的类型/using接线错误已定向修复，没有因编译重跑功能验证。

修改文件检查通过：134个所列文件的UTF-8、冲突标记/行尾空白、JSON/工程XML、Python语法及文档相对链接；109个修改服务端C#文件的 `server:reuse:check`；23个生产工程的依赖边界检查，无exe引用或循环；两个修改检查脚本的Ruff检查及所列文件的 `git diff --check`。源码清单和日志在 `work/tmp/five-service-map-s5/`，移动证据保留在模块记录所列路径。

未编译测试项目，未跑模块回归、联测、压力、故障注入、实际客户端或部署验证。未操作业务数据库、生成运行配置、启停服务或复制运行DLL。源码接线与编译不是实机或百人容量证明。

待集中测试：

1. 五服务按实际 pairwise key 启动、冷热资料加载、World 选择/Zone 入场/原初始化序列、错身份拒绝及真实 Ready。
2. Prepare/Commit/Applied/Finalize/Confirm/Release 每个断链点，已消费运输回执、重复/异 hash、迟到 Abort、未执行拒绝，恢复保持原操作和固定 RNG。
3. 普攻、单体/范围/链式/持续技能、装备事件、Buff/控制、耐久归零、耗材不足、死亡/复活与 AOI；预约只阻止真实冲突对象。
4. 同场景/分场景A的资产或Archive等待不阻止无关B移动、技能、Tick；敌方AOE受理不预占附近玩家、未来怪物，实际主目标/伙伴pet仍保持资格。同角色有关操作保序，各队列有界且公平。
5. 多目标死亡、奖励/任务源、背包溢出、拾取、限额/防重、自然来源迟回执与预算满，相关角色退休不受无关角色事件前缀牵连。
6. 在线 HP 不入库；正常离线/回选人/切图/停服准确最终捕获、实际 Committed/Release、Map/Game 独立失败或同时丢失，严格来源不重扣。
7. Gateway 唯一发送顺序、因果输入前缀、自然输出、慢接收/断开/丢 ACK、跨 actor/route generation 的迟输出拒绝；未知完成不更换原实例。

相关子边界见[共同账本及资产适配](five-service-common-operation-journals-20261014.md)、[Gateway与宿主路由](five-service-map-gateway-routing-20261014.md)及[场景运行迁入](five-service-map-runtime-extraction-20261014.md)；历史S4记录保留原阶段事实，不改写为S5的运行验收。
