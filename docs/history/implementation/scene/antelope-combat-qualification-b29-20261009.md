# 垂耳羚羊受伤资格与普通 AI 分离（B29）

> 2026-10-09 文档校正：本页单演员、mode3限定或无数量补刷等描述属于该批次；后续[B21生成器接入](scene-generator-business-adaptation-b21-20261009.md)及[全模式巡逻](scene-patrol-all-modes-adaptation-20261009.md)分别扩大固定生成和巡逻子集。受伤资格与AI资格仍分开；不能据新增mode0..6称路线事件、联动物件、导航、全部恢复生成或实机验收已完成。

日期：2026-10-09。当前样本：Impact `game.bin`，SHA-256
`21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`。
规范资料库：`work/runtime/sqlite/impact_client_18_0_1_58.db`，本轮只读；
包索引 SHA-256 `0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388`。

## 已确认的问题

用户报告只有一只垂耳羚羊不能被技能攻击。原服务日志
`work/logs/20261009/local-server-183527-727.out.log` 的 19:19–19:20，角色1
向 `0xC0000082` 发出 C59811 的51501、51502和C31053 mode0；三者均被
`biology-combat-inputs-unavailable` 拒绝。已收到真实请求且演员仍存活、可见，
不属于动作节点或客户端未发请求的问题。日志副本保存在本轮 exports 中。

`ZoneSession` 原判断把生物战斗属性资格和 `Placement.AiProfile` 合并。
后者额外要求可执行的普通路线、移动/追击字段；无法运行该 AI 的生物，
即使具备正常玩家受伤所需属性，也会被拒绝。横扫斩范围选取同样依赖 AI，
仅用于取得目标半径；第四档怒气范围还存在同类筛选。

生产场景编译复核 `0xC0000082` 对应 S002 原始布置140（source_row817），
生物40325「垂耳羚羊」，出生 `(218.857,350.803)`；不是按演员低位猜测布置编号。
`SceneBiologyPlayerCombatProfile` 有效：等级5、候选最终Defence206、Dodge14。
选定模型 M025020/picture25020，当前 BoundInfo `m025020`（source_row640）
提供候选半径 `0.964151`。AI2377的原始运行字段完整，`Field9=0`，
定义级 AI 工厂也可以构造 profile。

唯一失格来自该布置使用巡逻138（S002 patrol source_row360）：原列114为0，
`Route.Mode=0`；5个点均能编码。现有 `SupportsOrdinaryPatrol` 仅接入Mode3，
所以布置级 `CreateForPlacement` 返回null。该路线尚未接入可以限制普通AI执行，
却不应取消已具备资料的玩家受伤能力。证据见
`runtime-actor-source-audit.json`，包含原布置、路线、定义及生成资格的生产读取结果。

## 当前适配方式

玩家受伤资格仍要求真实存活敌对演员、同实例 incarnation、可见/距离、
完整当前战斗属性和效果状态。施法和装备资源校验沿用已有链路。
模型半径独立来自同版本、同生物选定模型的 `CandidateModelBounds`，
仅接受 Biology 类型、有限且非负的值；没有资料时保留独立缺口，不替换为0。

`SceneBiologyPlayerCombatProfile.BodyRadius` 提供会话距离输入；
`LocalScenePlacement.BodyRadius` 提供横扫斩范围输入。
AI 和自动攻击资格仍由原工厂负责；受伤不会自动授予巡逻、追击或反击能力。
木箱、土堆和普通 NPC 不会因此获得玩家受伤资格。

几何和伤害业务继续沿用已有 V15 候选算法，当前属性、模型、原始键和协议
仍来自 Impact。当前 BoundInfo 原列3..9布局及原列8的候选半径来源见
[普通 AI 接入](scene-ordinary-ai-business-adaptation-20261009.md)；
V15样本 ZoneServer SHA-256
`363784bd678708bfb54c767b7a2eb33e4313e0bb18a4bc28cebec051224bd42f`，
其玩家技能范围链 `CSpellToLife::HitTest@0xAB9FE0` 的来源见
[横扫斩 B28](../combat/sweep-skill-chain-b28-20261009.md)。
本轮诊断直接读取已有规范 Catalog 与服务代码，没有新增 IDA 查询或改写资料库。

## 复核记录

实际加密TCP短检采用规范库布置140、定义40325和原巡逻138，仅在隔离地图移动XY，
不放大HP或改动AI：普攻S219、狂斩51501和横扫斩51502均产生实际HP下降；
横扫斩完整三切片各有S8941，动作只执行一次耐久磨损。普通NPC和缺模型bounds
分别拒绝普攻及两项技能，保持资料缺口、不扣资源、不生成AI。该独立短检通过，
日志 `work/logs/20261009/antelope-b29-session-check.log`；私有编译0警告、0错误。

`SharedScenePlayerTargetSkillTests`与`SharedSceneFuryIntegrationTests`两组域短检通过，
覆盖无AI的静止敌对范围受伤、原主目标死亡后邻怪继续节点、一次耐久，以及
NPC、缺属性/半径和受保护状态过滤。日志
`work/logs/20261009/target-geometry-b29-domain-check.log`。
资料审计确认初始275演员及C82映射未变，AI仍为空；当前有2个已出生点受此次
解耦影响（布置140羚羊、200跳跳兔老大），另外9个活动点继续关闭。独立审计详见
[羚羊资格比对](antelope-incoming-combat-ai-coupling-b29-20261009.md)。

Server/GM最终常规编译0警告、0错误；本轮9个C#源/测试文件格式检查及RMI台账短检通过。
统一源码hook首轮除另一会话正在修改的`NpcShopPurchaseStore.cs`64–65行换行格式外
全部通过；该文件交由商店负责会话收口。本轮没有登记全量`server:test`通过。
相关日志为 `antelope-b29-build-final.log`、`antelope-b29-format-verify.log`、
`antelope-b29-rmi-check.log`和`antelope-b29-source-check.log`（均在当日logs目录）。

已于19:40统一更新运行副本：Server PID36276，GM PID32072；6545–6548/6580
五端口均监听，双方stderr为空，活动118处仍关闭，普通AI资格仍32处。
另一会话负责的全职业武器穿戴更改同批构建部署；商店候选的验证范围仍由商店会话登记。
完整运行身份见`service-observations.json`和`runtime-after.json`，
新日志为`work/logs/20261009/local-server-194021-964.out.log`。
更新前停止旧服务后通过SQLite backup保存一致快照，部署前后schema11、19个库存实例、
属性、位置与其他业务表均保持，资料库SHA未变，`database-comparison.json`全部校验通过。

本轮没有接入Mode0巡逻。旧阶段只执行已适配的Mode3路线；Mode0以及活动特殊路线
仍需按V15已读控制流补当前资料映射，不能把路线未接入误解为无受伤资格。
本轮原始产物统一位于
`work/exports/18.0.1.58_21b311448cd9/antelope-combat-b29-20261009/`。
此修复扩展既有 C31053/C59811 链路的正常目标范围，不新增 RMI 登记；
客户端画面仍以用户重新登录后的实测为准。攻击鼠标问题按用户安排留待后续。
