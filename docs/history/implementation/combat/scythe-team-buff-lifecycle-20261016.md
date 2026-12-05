# 职业队伍增益互斥与副武重置效果清理

日期：2026-10-16。承接[镰刀六选三与死亡保护](scythe-selection-death-protection-20261016.md)。本批接入现用五服务的Map/Game路径，测试留到集中测试，暂不部署。

## 证据与策略边界

当前资料仍从只读 `work/runtime/sqlite/impact_client_18_0_1_58.db` 的source_tables、field_dictionary与规范数据表读取；运行时复用Catalog，没有技能/效果ID白名单或并行定义文件。

- Impact game.bin：SHA-256 `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`，base `0x140000000`；packageindex：`0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388`。
- C_Spell.ini / 87列：`aa94bfb13d93d007ff8e17f672219b970cb560f429656f1a95cff85beaa4bd04`；C_Enchant.ini / 63列：`a3573239eb099f00801f26212613ad35fc53e0eae695b09fc05a11cfed5bffb4`。
- 本批重新预检Impact `192.168.1.9:13336`和V15 ZoneServer `192.168.1.9:13338`，读取实际模块、完整输入哈希和base。V15 SHA-256 `363784bd678708bfb54c767b7a2eb33e4313e0bb18a4bc28cebec051224bd42f`，base `0x400000`。原始查询/失败输出和只读诊断在 `work/exports/scythe-team-buff-reset-20261016/`，不进入Git。

| 层次 | 结论 |
| --- | --- |
| 已确认的当前资料 | target3、职业mask非0且技能bit13的一类共21条，包含52508狂魔之力、52559鞭策、51508大地之力等；不是所有友方技能。52508/主武52563均为冲突组12508，flags=`0x800040`，原36耗材14586。当前说明明确主副武队伍增益择一与重置副武移除 |
| 已确认的源码缺口 | 原效果实例只有Caster与ConflictGroup，不能区分不同职业的队伍Buff来源；不同组可同时存在。Game副武重置只发ResetFury，缺真实Map效果清理提案与共同完成值 |
| 已确认的V15业务参考 | SetWeaponType `0xA06C50`在`0xA06EED`调用RemoveAllRemoveChangeWpEnchants `0x9D94F0`；后者先清保存项，再RemoveAllEnchants。CCheckRemoveChangeWeapon `0xA1F960`读取效果bit23；执行普通End命令。RemoveEnchantsFromTeam `0x9C0910`按施法来源移除队友效果 |
| 本地候选策略 | bit13 + target3 +职业mask识别互斥能力；同一施法者/不同技能组或职业mask的旧队伍Buff及其来源后续效果整体撤销。换职业时本人按bit23撤销，并撤销自己施加的同类队伍Buff/bit23效果；其他队员身上其他施法者的效果保留。当前客户端这些位的完整执行消费者、跨职业优先级和实机时序仍待验证 |

V15的IsForTeam `0xB49990`读取的是实例运行位11，不能当成当前静态技能bit13的直接证明。RemoveReplaceableSpell `0xA3D380`显示来源/等级与替换槽控制，未据此照搬旧槽号或旧ID。部分整体反编译失败，改读已登记汇编；没有把失败结果写成已确认算法。此批没有确认新SQL字段语义，原flags容器及未知字段保持原状。

## 公共效果来源与互斥

CandidateEffectSkillOrigin保留技能、技能组、职业mask和队伍增益能力，由当前SpellSource生成。每个活效果实例在原Owner中持有来源，随准备图Fork与SameOwner校验；普通子效果、独立子效果队列和周期保持来源；移除/到期清理来源。End阶段使用原来源上下文，不能继承正在施加的新技能。来源仅是原效果所有者的运行元数据，没有第二份Buff/属性账本。

只有通过RootAdmission并实际添加/刷新的根效果才替换旧队伍Buff；概率未通过、条件抑制或提案失败不会提前删旧效果。替换与新效果安装同属一个CandidateEffectBatchProposal，复用Cleanup、控制撤销、时钟、护盾、属性来源快照与原生Buff发布。

撤销范围按准确Caster incarnation查旧受益者，不局限新技能半径或当前队伍名单。21条职业资料共享此入口，主武根替换仍按原技能组归属；普通友方技能不会自动互斥。Map施法预约补入原受益者，效果切片在新/旧受益者被真实资产操作占用时延后，不重复扣耗材或重掷本次伤害。

为使离场/换图后的旧incarnation不残留这一来源，Map退休Freeze在捕获最终状态前撤销本次新增来源追踪的队伍Buff，并取消该来源的待办队伍子效果；受益者有未完成操作则等待原操作。此为本地来源寿命策略，尚非Impact官服离场算法确认；无该能力的普通DOT/HOT继续沿原离场后到期路径，未扩大为清空所有他人效果。

## 副武重置共同完成

1. Map按原请求道具的公共WeaponClassReset能力识别重置，发现本人及真实受益者，取得原SceneMapActionReservation。参与者变化则释放未使用预约后重新捕获，不在未预约角色上修改状态。
2. Map在扣券前构造PrepareWeaponClassChange，固定撤销、End/控制/属性变化以及新职业mask；外部已知效果缺原回滚所有者时给定位诊断。通用SceneMapPreparedEffects由原自用道具准备机制抽出，复用完整预检、ReserveStorage、Rebase、HP/世界动作和提交出口，自用道具原资格限制继续保留。
3. MapGameWeaponClassReset只传cut ID、前后职业mask和固定变更摘要。Game核对原角色/源请求/前置职业，沿已有PlanWeaponClassResetMemory与统一InventoryConsumptionStore规划扣券，原样回传Map的实际清理值；未收到真实准备值不能完成重置。
4. Map在Prepare阶段验证原cut/摘要及前后职业，Finalize时安装原清理图、停止旧施法并取消原队伍增益待办，再安装Game职业/属性；共同完成前不发布。不因发送失败重做扣券或清理。清理提案被弃用、Game拒绝或共同操作未提交时，不动活Buff及职业mask。
5. 职业mask只允许普通登记时增加；移除必须走准备好的职业变更。新副武选择后同步公共运行mask和被动标记，避免重置后仍被旧职业所有者拒绝。ResetFury对无怒气owner的活角色幂等通过；现用Map重置保留主斧owner，清值后仍可正常产气。

重置者本人清除bit23标记，包括来自其他施法者的同类效果；对其他受益者只撤销重置者自己的来源。无此标记/能力的效果保留。耗材与重置券沿现有Game资产提案、共同完成和Archive后台保存，没有额外PG连接/技能存储表。

## 验证与待集中测试

本批只做必要增量编译与修改文件静态检查。新增ScythePartyBuffLifecycleTests，登记到现有EffectCommandFactoryTests；未编译测试项目、未执行功能/模块/联测/并发/故障/恢复或全量测试。

待集中测试：

- 镰刀主武52563/副武52508与另一职业队伍增益双向切换；同组刷新、不同施法者、半径/队伍变化、旧受益者不在新范围、普通友方技能拒绝边界。
- 未提交、陈旧、重复、被抑制根与失败提案；旧属性、控制、来源元数据/图标和时钟同步撤销。
- 无券、条件不符、资产版本变化、参与者忙、Game拒绝与共同完成重放；确认失败不扣券、不删效果，成功一次扣券/清理。
- 重置本人bit23与对队友的来源撤销；保留他人对其他队员的增益；选择新副武、继续施法、主斧重置后的再产气。
- 旧施法/队伍子效果不会在清理后重加；换图/断线/重连/死亡退休时来源撤销及受益者忙时等待；普通DOT/HOT离场到期行为不退化。
- 共用准备机制的自用道具/场景事件资格、Buff显示源、MaxHP收缩与实际客户端表现。

Map与Game修改项目最终增量编译均0警告/0错误；20个生产修改文件server:reuse:check通过，所选文件git diff --check通过（仅换行提示）；新增文件空白与本报告相对链接检查通过。测试工程未编译，测试用例未执行。

本批未部署、未重启服务、未修改业务PG或静态SQLite。源码接入不代表原生UI或职业整体验收。
