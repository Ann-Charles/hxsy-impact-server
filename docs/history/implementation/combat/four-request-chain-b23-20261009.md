# 四条原全拒绝请求的成功子链（B23）

日期：2026-10-09。用户要求先走通既有拒绝入口，后续追完整条业务，不用拒绝占位计进度。
本轮C56923、C5016、C31053、C59811均已有明确资格内的真实成功路径：接收、服务端资料和状态校验、
权威变更、关联通知及当前客户端消费。它们仍是四项RMI的支持子集，不能计为全部模式/家族完成。
本轮必要编译与短检已有记录；阶段最终统一检查已通过，95组服务端检查全部成功，实机验收尚未完成。

## 方法：业务确实参考V15，当前客户端负责适配

V15已经读清的稳定控制流、算法、状态机、事件时序直接作为C#候选业务实现，
没有要求先在当前客户端重新寻找一个服务端才能移植。当前Impact证据用于确定协议编号、
字段宽度/布局、资料列、资源ID、模型动作及原生通知消费者；这两个职责同时存在。
遇到当前明确新增宏时记录缺口，已知开始条件失败的完整child则按V15真实空路径执行成功。

V15参考模块为`ZoneServer`，base`0x400000`，SHA-256
`363784bd678708bfb54c767b7a2eb33e4313e0bb18a4bc28cebec051224bd42f`，仅由指定13338 MCP读取。
当前Impact为`game.bin`，base`0x140000000`，SHA-256
`21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`；当前13336 MCP独立核验。
规范库绑定资源索引`0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388`，
运行只经hash-checked Catalog读取`work/runtime/sqlite/impact_client_18_0_1_58.db`，不另建运行JSON定义源。
详细约定见[服务端参考与适配政策](../../snapshots/20261016/project/server-reference-policy.md)。

| 当前请求 | 当前成功支持范围 | 实际变更与关联通知 | 明确剩余范围 |
| --- | --- | --- | --- |
| Zone:21 / C56923 | 已保存普通NPC商店上下文、coin1、plain type57/58；NPC10836→store151全部3个真实商品索引 | 最新NPC/lease/AOI/范围/原生索引复验；SQLite扣金币与库存合并/分配同事务；S17962→S30580→S49136完成刷新 | 买回mode1、出售、装备品质/随机扩展、其他币种、非零availability过滤集 |
| C5016 | 即时self/no-target、无cast/冷却/特殊参数的type57，全效果列表固定8006个人货币key2/4/7/14 | 校验源实例和全数量；全币种额度先校验；同事务扣物/删空槽并更新最新余额JSON；S17962库存与S30580绝对余额 | 经验/熟练度、账户/家族货币、8028/8036、type62/type104及箱包奖励完整事务；不能将药水数量乘成即时回血 |
| Zone:5 / C31053 | mode0正常一级class4对可见普通type5目标；实际主手斧或无有效主武动作；已资格2085/2091装备贡献、active Fury；mode2取消 | 正确动作/timeline/范围；完整gear验证→OnAttack→双方存活重验→原子耐久→post-receipt伤害；S219起手/结果、HP、实际威胁、唯一死亡及已资格死亡清理 | mode1、其他职业/等级/武器与非零wave、未知装备宏、复杂目标关系/效果、奖励/掉落 |
| C59811 | 一级class4已登记狂斩51501、真实有效主手斧、当前四体型动作与已知无51545/50370复杂child条件的正常目标 | cast资格与独立CD/actor门槛；S40994/S16863；首impact OnAttack→first-hit wear→公式伤害→HP/S8941；怒气S8034、四档永久buff/属性、第四档51245范围结果S45144 | 横扫斩51502完整方向/范围、其他技能/职业/等级、满足烙印或自身特殊child条件、复杂属性/关系/装备效果 |

## 普通商店与数量使用

商店请求只携带index/NUMBER/mode，不相信客户端itemID/price。
V15 `BuyItems@4D7820` 的ShopOp、谈话范围、普通币unit取整及数量规则已移植，
本地SQLite将扣款与入包放进同一事务，外发结果均在commit后。
store151的原生索引0/1/2分别为30702、30703、30711，普通材料与单件配方都实际可买；
购买资格不错误套用装备/使用等级条件。当前S49136是无正文商店刷新通知，
未把音效末端误作pending锁。完整链及短检见[普通NPC购买](../items/npc-shop-purchase-adaptation-b23-20261009.md)。

数量使用复用V15 `GainCoin.Init@B03000 → CanExecute@B02F10 → Execute@B02E30 → GainCoins@A000F0`。
当前8006宏、货币key/容量和S30580布局由Impact独立对应。
全批量全有或全无是当前quantity入口的明确本地事务策略，失败不消费部分物品。
有施法时间、冷却、特殊参数或混合未知效果的定义不随同放行；
箱包抽组来源及V15算法已读，不把资料候选数当成可用模板分母。
见[数量使用货币子链](../items/item-batch-currency-chain-20261009.md)和[箱包来源](../items/item-batch-fortune-source-20261009.md)。

## 实际装备、普通攻击与狂斩

当前主手斧由真实group0/slot5模板和实例确认，type9/part9对应职业mask4；
10002/10003及初始三件防具按已映射完整贡献重算。
强化阶数/潜力/倍率保留，支持2085六属性和2091命中与Fury在同一百分比前基数合成。
未知2044/2123/2911等仍保留在`UnappliedEffects`，限制真实双向战斗，
因此“保存0..30阶”不等于所有装备档位已经可战。
没有通过空武豁免狂斩武器资格，也没有把零耐久实际武器当不存在。
最后耐久归零撤销完整武器贡献，HP/MaxHP变化与共享receipt同步；
普通后续可选1020无有效武器动作，技能正耐久资格失败。

普通攻击参考[V15玩家普攻函数链](../../research/v15/v15-player-ordinary-attack-reconstruction-b19-20261009.md)，
当前动作真实斧family3→1320，无有效武器→1020。起手/结果与HP有独立事件快照，
source lease和目标incarnation阻止重登/重生后旧计划继续伤害。
普通OnAttack后的死亡重验早于实际wear/基础伤害；技能first-hit资源发生于实际impact，
cast接收时只验证资源，不提前代替首次命中。
完整装备范围见[主武与原子耐久](../items/main-weapon-combat-adaptation-b23-20261009.md)及
[强化与战斗资源](../items/main-weapon-strengthening-integration-b23-20261009.md)。

狂斩读取当前原4动作2029、原56/59系数105、实际Formula key1的OnceDamage36，
不将learned登记值盲目当所有技能公式等级。当前原10=8提供V15 actor门槛候选，
原38=20提供基础CD；速度4/一级空CD效果分支候选CD19tick。
四体型Motion以实际literal hit调度，不套普攻interval−4缩放，也不把辅助 `_hitN` 编成多段伤害。
资料/当前开始回包与时序分别见[当前技能输入](targeted-skill-current-inputs-b23-20261009.md)与
[技能定时](player-skill-timing-adaptation-b23-20261009.md)。

## 怒气为何采用V15

怒气本来就是V15已支持的业务，本轮已直接移植：

```text
ISpell.OnCast@AA47D0 → GetFury@A9DE20
  → 成功施法加入当前key0 delta，上限100，创建首次+1秒事件
  → CEventCharacterFuryTime.Execute@D046E0
  → 按衰减前值选21..40/41..60/61..80/81..100档
  → 同组buff替代/属性/周期、衰减、当前值通知、actualNow+1秒

第四档 type1 → CEnchant.OnAttack@B48260 → CEnchantMgr.OnAttack@B50E70
  → 7001 mode4/friend0 → 来源自身中心R6选敌
  → CEC_Damage.Execute@AE8C10 → CalculateMagicSkillDamage + critical
  → 实际HP/威胁/死亡 → 当前S45144（自身应用客户端HP）

普通怪近战每cut → ILifeEntity.OnEnhanceDamage@A34BB0
  → 2034 p1/HurtType1通道减伤 → 最终取整 → GetHurt/HP
```

V15参数384=6作为集中、注明来源的候选衰减；当前官服变化独立一致。
当前档位ID由规范库四档宏族解析，再用同版官服51241..51244图标核对，
没有直接复制旧ID或偏移作为Impact事实。2085攻击比例1/2/3/5%，2034普通近战减伤1/2/3/4%；
period原38=10tenths与永久图标duration−2分开。
第四档原43=1实际是OnAttack，miss可触发，不能误接成每次伤害后的OnHit。
来源first-action去重、递归guard、数据库忙重试和trigger先杀主目标的退出顺序均按已读V15保留。

当前51245完整1003宏使用caster valid level1→Formula36，已完整审计当前18135个Spell行的
分号effect列表无关联SSpellData。伤害走真实公式及当前装备攻击，不写死伤害。
S45144已有同版8条官服实际结果支持，发布时协调HP基线避免再发同量S53742。
狂斩child需要51545、周期child需要50370，本轮已知缺少这些条件时按V15真实失败开始条件
抑制整个child，基础技能/怒气正常执行；未知效果状态仍保留资格失败。
函数、字段、算法、原始证据和必要短检集中见
[玩家技能效果与怒气适配](player-skill-effects-fury-adaptation-b23-20261009.md)、
[当前怒气字段](skill-fury-chain-20261009.md)及[第四档原生通知](fury-on-hit-native-notification-20261009.md)。

## 验证与本阶段记录

模块短检已经覆盖购物扣款/入包一致性、批量货币全有或全无、真实主武与耗尽、
完整资料列表读取、首impact资源、同来源AoE多目标/范围/威胁/唯一死亡、
数据库忙时不暴露未commit档位或重复已提交伤害、原生通知与HP基线。
每个模块报告保留自己的日志和范围。最终`uv run --frozen task check`退出0，
包含95组服务端检查、登录器、GM、协议与工具自测；日志为
`work/logs/20261009/full-chain-b23-check-final-2.log`。
此前格式前置失败的日志保留，格式修正后本次统一检查完整通过。

本地服已切换为本轮独立运行副本，PID8048，6545–6548监听正常、stderr为空，
运行DLL与本轮构建DLL哈希一致。登录器保持运行，当前规范SQLite SHA-256仍为
`badc1511ad4c423ff57c6a68773c910ca254ed78c34ac3d52c0159ae1c9093a1`。
批次运行与验证清单位于`work/exports/18.0.1.58_21b311448cd9/four-request-chain-b23-final-20261009/`。

RMI工作台热加载验证为97/1140（8.5088%）已具成功支持子集，114项注解、105项codec、
17条关联链；62项原实机子集计数未增加，5项源神拒绝入口保持真实缺口。
这是独立消息的支持子集计数，不是完整消息家族或V15全业务完成率。
新的[进度报告](../../research/impact/rmi-migration-progress-20261009-b23.md)及其比较/进度快照保留当前哈希，旧B22原件保留。
真实NPC购买/背包与金币、
普攻动作/耐久、狂斩CD/飘字、怒气条/永久buff/第四档效果均待登录实机观察。
