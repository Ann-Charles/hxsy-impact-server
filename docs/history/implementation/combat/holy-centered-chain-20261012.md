# 圣剑自身施法与弹跳目标发布修复（2026-10-12）

后续更正：[V15链式控制流复核](../../research/v15/v15-holy-control-flow-20261012.md)区分
ClientMultiSpellBlastOK与逐跳ClientSpellBlastToLife；本页S42606“接力消息”命名
过强，应视为当前多目标出招候选。已做的锁定链／TCP验证不等于原生逐跳状态机与画面验收。

## 故障与修复

实机角色17的日志 `work/logs/20261012/local-server-164923-237.out.log`：
18:19–18:20，霜冰裂52604、圣念激发52606均收到C41097，被旧跳跃入口拒绝，返回S1978。
圣雷破空斩52607正常收到C59811，已有shape9选敌和两次命中，但没有发布原生接力目标链。

本批更正自身请求映射：C41097／Zone ordinal17为 `u16 skill / f32 facing / u16 flags`。
此前圣剑接入记录把它误写成28196，合成TCP测试也使用了这个错误常量，导致测试通过而真实输入失败。
28196／ordinal16是独立XY位置请求，由14052DB30构造；本批撤掉其错误的八字节自身请求处理，位置技能仍待独立接线。

C41097先区分当前原生保留的62005..62008运动输入，其余进入共用自身技能接纳入口。
学习、服务端登记、target_mode、武器、冷却、资源及宏资格继续统一检查；没有按圣剑技能ID加成功例外。
霜冰裂和圣念激发共用这个入口，普通和圣能爆发均已定向验证。

shape9技能在出招阶段锁定有序目标ID、出生实例和XY，发布S16863后补S42606。
后续命中使用同一条锁定链；目标死亡、离场或实例更换会截断该链，不临时补另一只怪。
原有按目标属性计算、效果入口、两次命中和一次耐久消耗继续复用。
准备中的技能在蓄力完成后才锁定目标链，短按转普通仍保留圣能，成功路径仍不发送S63186。

## 当前Impact证据

本批开始执行 `uv run --frozen task ida:check`，通过13336 MCP核对输入 `game.bin`，
SHA-256 `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`，image base140000000。
资料仍读取规范SQLite与Catalog，资源索引SHA-256
`0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388`。
原件位于 `work/exports/holy-centered-chain-20261012/`，所有地址只适用于该样本。

| 已确认链路 | 地址／内容 |
| --- | --- |
| 自身短技能发送 | 14052F2F0模式0..3的inline1414CC4A0构造，模型朝向与输入标志；1404EB160序列化 |
| 当前注册 | 14114BD93／14174C7E0＝C41097；位置请求14174C7E4＝C28196 |
| 接力目标消息 | Zone821／S42606，factory1410E3480；vtable141582D80对应wrapper141175970 |
| 接力消息读取 | 141137340：cast、演员数组、skill、cooldown、X数组、Y数组、第三数组、action、末字节 |
| 客户端消费 | 141175970→140435F60→140476110→14052CD30→1404DC2D0，写入当前技能的目标和后续目标／位置队列 |

S42606载荷：`u32 cast; u16 count + u32 targets[]; u16 skill; u32 cooldown;`
`u16 xCount + f32 X[]; u16 yCount + f32 Y[]; u16 auxiliaryCount + u32 auxiliary[]; u32 action; u8 opaque`。
演员数组由140492B50读取；XY及第三数组由140318CD0读取。
已确认该客户端状态消费路径；第三数组和末字节仍为空／零候选。

范围算法保持既有候选：原41作为每跳范围、原42作为首目标之后的追加数量，最近敌人优先且不重复。
52607当前shape9／extent2／追加3，正常两次命中，爆发由Variable映射对应子技能。
本批没有新确认原42的完整原生语义，继续保留field_042，不为命名而推断。
S16863→S42606的本地发布次序已保证先建立技能状态再更新目标队列；官方完整时序和实际渲染仍待实机核验。
本批未使用V15新证据。

## 验证与边界

增量编译成功，0警告／0错误；六个生产文件 `server:reuse:check --files` 通过。
定向验证共四组：

- 当前C41097自身请求：52604／52606普通、爆发、重复施法，实际伤害、减伤快照和爆发周期回血／领域。
- 52607普通／爆发：三个有序敌人均受伤，远处敌人不受伤，S42606每次出招只发布一次；独立PacketReader核对演员顺序、每个XY、skill、cooldown及尾部。
- 原生按住／短松开及成功不误发中断：复用本批已通过记录。
- 共用玩家目标技能定向组与水中跳跃TCP回归均通过，包含拒绝62007的原生边界。

测试记录：`holy-centered-chain-tests.log`、`holy-centered-chain-tests2.log`；
构建及复用记录：`holy-centered-chain-build4.log`、`holy-centered-chain-reuse.log`，均在 `work/logs/20261012/`。
可重跑入口：`uv run --frozen task server:holy-centered-chain:check`，只跑对应四项，不跑全量。

共享装备接口新增重载导致30处旧测试的target-typed `new(...)`编译歧义；
在CostumeInventoryTests、CostumeRequirementTests、InventoryAutoEquipTests、OrdinaryWeaponEquipmentTests、
RemainingEquipmentTests仅补首个参数的明确InventorySlot类型，业务语义及装备实现未变。

TCP通过不等于渲染验收：霜冰裂／圣念实际画面、圣雷破空斩的接力特效仍待用户重连核对。

## 运行更新

18:45复用已通过验证的完整构建及依赖，按公共重启入口更新PID35916。
DLL SHA-256 `B174516DF777A0912E0592831CF03852596EF4E7003668848CDA926A1B1AC70D`，
运行副本与构建相同；6545..6548均由该PID监听，health=`ready`，stderr为空。
日志 `work/logs/20261012/local-server-184516-803.out.log`；运行身份保存在忽略状态文件`work/runtime/local-server.json`。

首次启动新增S42606注解遗漏必填LocalPolicies字段，RmiCatalog拒绝加载并退出；
已补齐，追加“Version-bound RMI annotations, channel isolation and unknown-field preservation”定向验证通过。
第二次启动复用同一完整构建，没有因部署重复编译／测试或迁移数据库。

## 2026-10-12 技能提交拒绝诊断补充

已确认：运行日志中角色17在19:03:25成功发布51173／51167／51177，
19:03:35移除51173，19:03:37起多种技能连续报
`skill-effect-proposal-stale-at-commit`；自身技能另报`self-skill-effect-commit-rejected`。
旧错误是公共提交返回false后的汇总，不能据此确认真正的版本过期，也不能认定51173就是根因。

本批在SharedSceneBuffAttributes的公共提交入口补充具体拒绝诊断并同步输出运行日志，
保留原有失败返回及不提交伤害的行为。区分提案非当前、周期提案占用、对象失效、
怪物属性核心缺失、世界动作准备失败、周期生命值资格失败、来源快照变化及Buff属性批次异常。
记录提案／运行版本、预约占用、生命值提交模式和对象ActorId／出生或会话身份；
世界动作附命令类型及来源／目标，属性批次异常附当前准备对象。
SharedSceneCombatControls同步补自身效果的提案、控制状态、对象及Buff通知准备失败原因。

验证：仅增量编译Impact.Server成功（0警告、0错误），两个修改生产文件的
server:reuse:check及对应git diff --check通过；未编译测试项目、未运行回归。
待集中测试：各拒绝分支日志、成功路径、Buff到期后再次施法、换目标及自身技能。
本批未更新运行副本；新诊断须在后续授权运行更新后才能用于实机根因定位。
