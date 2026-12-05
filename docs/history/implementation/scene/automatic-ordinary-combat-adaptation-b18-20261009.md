# 共享普通 AI 自动攻击候选接入：B18

> 2026-10-09 文档校正：B18内部TryDamage建立仇恨的测试不是玩家请求验收。后续玩家普攻入口确认为C31053，C59811是目标技能，见[B19普攻协议](../../snapshots/20261016/protocols/ordinary-player-attack.18.0.1.58.md)、[B23成功子链](../combat/four-request-chain-b23-20261009.md)及[B28修复](../combat/combat-live-fixes-b28-20261009.md)。本页PID39016与未接入清单只描述B18快照。

日期：2026-10-09。持续目标 active。本批把已确认当前 KFM 动作、当前 Motion 时序、V15 普通业务候选
接入独立共享调度、SQLite 生命提交及每连接表现发布。该批原生玩家攻击入口、活动生成器、复杂NPC交互与实机验收仍未完成；后续子链按页首链接分别登记。

## 版本与证据

当前 Impact `game.bin` base `0x140000000`，SHA-256
`21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`；
packageindex `0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388`。
唯一 canonical DB SHA-256 `41ba1538a37999c8bde9571279b287083c1de7e41d459f8380a41eb80e73c0e6`，
core schema5/model extension1，八份原始模型 payload 保持；本批只读，不新增表或平行 runtime 文件。

V15 ZoneServer 13338、base `0x400000`、完整 SHA-256
`363784bd678708bfb54c767b7a2eb33e4313e0bb18a4bc28cebec051224bd42f`。
当前/V15新 MCP 分析分别 fresh check 并核真实模块/hash；不跨会话替代。
当前动作完整来源、parser、registry和KF惰性加载见
[KFM动作研究](kfm-action-registry-b18-20261009.md)；
旧起手/切片责任见[B17通知](../../research/v15/v15-ordinary-attack-notification-reconstruction-b17-20261009.md)。
本批显式action与三个独立TCP案例见[当前动作消费](../combat/ordinary-explicit-actions-b18-20261009.md)；
当前对白/事件与旧真实转发入口见[生成事件研究](../quests/scene-event-activation-reconstruction-b18-20261009.md)。

## 当前映射与本地候选

八份完整当前 KFM 共190个动作、4,926个 transition，解析到EOF。
七个m模型共覆盖47处生成怪物，均有真正正动作1020/1120，无1220/1320；N419六处只有1/2/201。
`ClientModelActionCatalog`一次读取 hash-checked canonical payload，返回原action/KF路径/sequence index；
记录复制、边界、完整格式、重复/异常输入隔离，不把 sequence index 当action号，不读取work分析JSON。
当前 model `EC33B0`先登记原action和非空sequence占位，`EC20E0→EC37F0`播放时惰性读KF。
静态action确认仍不保证每个实时实例能加载KF或通过live gate。

当前 `140471710` 对显式正action直接使用，只有-1或manager DWORD+120的0x200状态才调用默认selector；
构造该DWORD为0。动作登记的QWORD+112 mask及byte304的0x10默认家族不是同一状态。
因此未找到默认家族所有writer不再作为显式正动作候选的全局阻断。
本地显式选择当前1020/1120，双方合格时按当前base数组3:1候选权重；缺某动作只从已合格动作选，缺hit/end不造fallback。

`SceneAutomaticOrdinaryAttackProfile`要求普通AI、同源当前KFM注册、已确认NIF/Motion key、有效当前hit/end、
level1..100、Wave0及明确低等级空战斗效果候选。计算Final属性/Recover修正间隔/切片均标V15业务候选。
时间采用已记录秒→tenths截断与缩放，本地无flight；不冒充包含旧XYZ飞行偏移的完整重演。
静态type2/3、特殊/未知AI、N419或资料缺口均不能得到自动profile。
生产Catalog/独立runner共同确认32处、64个正action引用；10处其余普通AI
（168–171、187–191、436）被当前来源的候选NoAttack标记排除。
未扩张生成或移动：五分钟仍391生成/68延后/338静态/42普通AI，type2/3移动和自动资格均0。
移除新增动作/profile元数据及两段解释文本后，B17其余逐行出生、HP、等级、巡逻、时间资料全部相等。

## 实例调度与持久化

`LocalServer`独立100ms timer调用 `SharedSceneInstance.DispatchOrdinaryCombat`。
Snapshot、AOI刷新、玩家连接数不驱动攻击；一次dispatch每演员至多一个cut，无逾期追赶循环。
AI仍以实际非零已提交玩家伤害产生passive threat；当前ScanChance全部0，没有人为添加主动仇恨。
只有CombatAwaitExecution、目标lease/alive/范围合格、无NoAttack/NoMelee、间隔到期才起手。
同一模型动作、命中/暴击/总伤害只计算一次，cut均分并将余数放最后，Miss只保留首cut。
Range/guard/Return、目标lease/cache revision、双方死亡与incarnation变化取消未结算计划。

目标必须有当前class4/level1来源缓存及会话提供的正常本地候选持久化能力；未知属性/职业/等级不补零。
`ZoneSession`绑定account owner及 `CharacterCombatStore`，在共享health gate内同步BEGIN IMMEDIATE/验证owner、MaxHp、
正level和原qualified cache，再 `json_set(CurrentHp)`，保留未知未来JSON字段。
完整result/profile/scene receipt在commit前构造，返回同一receipt后共享场景更新HP，随后追加cut事件。
SQLite busy/locked重试同一roll/cut；已拒绝事务与损坏JSON隔离该lease，不把未知异常盲目当可重试。
当前SQLite自身HP若旧值只作provenance，扣减以共享权威HP为准；属性/最大HP失配在写前拒绝。

共享有限journal绑定sequence、attacker incarnation、target lease、起手/成功cut、计算量及实际health change。
每连接独立cursor；新view从当前sequence开始，不重播旧攻击；截断落后的view只补HP并推进cursor。
当前其他玩家未通过本连接外观协议登记，只向自身target且刷新前后已知biology source的连接发S219。
连接先发最终减已发送HP的S53742，再依序起手正action/每cut FFFF；同刷新多cut是累计HP先同步，
不是每cut重复扣一次HP。飘字可超过实际扣减，不把raw4当已确认死亡位，不合成S45144效果ID。
当前线格式/广播边界见[普通表现协议](../../snapshots/20261016/protocols/ordinary-melee-presentation.18.0.1.58.md)。

## 验证与未完成项

新测试覆盖完整当前KFM/action来源、合成格式边界、独立共享时钟、并发只执行一个cut、等时cut、
末段余数、冷却、miss、range/lease/cache取消、SQLite失败/重试/owner/cache/坏JSON拒绝和未来字段保留。
RSA/RC4 TCP覆盖自身target过滤、HP先于S219、重复刷新无重发、新view/首次source显示不重播以及失败无cut结果。
独立peer指出signed16高半动作、journal截断、单模型双diagnostic Add与坏JSON异常；根实现均已修正。
Profile入口也独立拒绝非type5，即使直接调用方误传普通AI；canonical type0/2/3/13探针均拒绝。
首次统一check中新增坏JSON测试夹具违反既有json_valid约束，修正为合法JSON但错误profile结构后重检；
初次RMI annotate因新报告尚未落盘而拒绝引用，报告落盘后导出/独立核对通过，失败日志保留。
最终检查、五分钟生产场景、运行副本及完整文件hash以本批 `batch-final-validation.json` 为准。
统一check第二次退出0，74组已注册服务端回归均PASS且canonical未SKIP；源文件定向格式检查0。
独立运行副本PID39016已核ready、6545–6548、stderr空、0连接且无game/launcher/GM。
运行与构建DLL SHA-256同为`6477870ccb9f6b119ae773e98bdbf22be6ef8840ebfb986f70bc3d61286108e6`。
独立资格复核见[peer报告](../../validation/automatic-combat-qualification-review-b18-20261009.md)。

RMI数量/对应不扩张：V15 scoped1212（PC863）、Impact1140（1129唯一wire）；
11确认业务、46业务候选、769顺序候选、37未映射，106项注解。新comparison-v9仅更新S219当前实现/证据，旧v8保存。
新注解保持semantic partial/clientValidation pending，不把候选算法或合成TCP改成当前完整协议/实机证据。

B18阶段C59811目标技能仍返回原生拒绝；玩家原生普攻请求实际是C31053。因此本批内部TryDamage engagement测试不能证明玩家普攻或目标技能已经接入。
木箱/土堆静态移动策略、391生成/68延后和出生点158/159抑制保持；411/432与412/433的任务/活动条件尚缺执行消费者。
新找到S002 placement12/Biology10218的条件对白触发825→830及833，关联158/159；
当前目录拒绝这些条件与动作，因此本地不能通过这条对白触发生成。
V15 `8F0C70→87EBC0`将已知event/actor以CheckTrigger转发Mission，即使返回1也不证明送达或条件成功。
Reborn全分支146引用/58原placement、Trigger178；原先首分支122统计保存为历史，
不据反向引用猜5/6/7/8启停枚举，不强行把411/432替换为412/433。
NPC简单无条件Talk/Service与商店开窗已有实现；条件对白、事件宏与复杂交易仍未放行。
下一步优先接当前玩家攻击业务及任务/活动生成消费者，随后完成复杂交互；原生游戏未运行验收，目标继续active。
